namespace Vairas.ChatBackend.Business.Services;

/// <summary>
/// The document stored with a prepared action (<see cref="ToolInvocation.Preview"/>). It records who asked, what was
/// shown and on which state of the data it was based. Its hash is the fingerprint a person confirms, so every field
/// and every name here is part of a stored format.
/// </summary>
public static class PreviewDocuments
{
    private const string SchemaField = "schema";
    private const string ActorIdentityField = "actorIdentityId";
    private const string ActorUserField = "actorUserId";
    private const string ActorSessionField = "actorSessionId";
    private const string ExecutionProfileField = "executionProfile";
    private const string CommandDigestField = "commandDigest";
    private const string OwnerPreviewVersionField = "ownerPreviewVersion";
    private const string KindField = "kind";
    private const string ArgumentsField = "arguments";
    private const string SourceRevisionsField = "sourceRevisions";
    private const string DisplayedPreviewField = "displayedPreview";

    /// <summary>
    /// The document of an action the owner agreed to prepare. In a conversation that carries actions out it also
    /// binds the browser session of the person and the digest of the command the owner will receive.
    /// </summary>
    public static JsonElement Prepared(
        ToolInvocation invocation,
        Conversation conversation,
        OwnerPreview owner,
        ChatActor actor
    )
    {
        var document = Wire.Element(
            new
            {
                schema = PreviewSchemas.Consent,
                actorIdentityId = actor.IdentityId,
                actorUserId = actor.UserId,
                schoolId = invocation.SchoolId,
                conversationId = invocation.ConversationId,
                toolInvocationId = invocation.Id,
                toolName = invocation.ToolName,
                toolContractVersion = ToolContracts.Tools,
                targetContext = TargetContexts.Scheduling,
                operationId = invocation.OperationId,
                ownerPreviewVersion = owner.PreviewVersion,
                kind = owner.Kind,
                arguments = owner.Arguments,
                sourceRevisions = owner.SourceRevisions,
                displayedPreview = owner.Display,
                expiresAt = invocation.ExpiresAt,
            }
        );
        if (conversation.ExecutionProfile != ExecutionProfiles.ConfirmedLessonActions)
        {
            return document;
        }

        var executable = JsonNode.Parse(document.GetRawText())!.AsObject();
        executable[SchemaField] = PreviewSchemas.ConfirmedLessonAction;
        executable[ExecutionProfileField] = conversation.ExecutionProfile;
        executable[ActorSessionField] = actor.SessionId;
        executable[CommandDigestField] = LessonActions.Digest(owner.Kind, owner.Arguments, owner.SourceRevisions);
        return Wire.Element(executable);
    }

    /// <summary>The document of an action the owner refused to prepare, or that was asked for with unusable arguments.</summary>
    public static JsonElement Refused(ToolInvocation invocation, JsonElement arguments, string code, ChatActor actor)
    {
        return Wire.Element(
            new
            {
                schema = PreviewSchemas.Refused,
                actorIdentityId = actor.IdentityId,
                actorUserId = actor.UserId,
                schoolId = invocation.SchoolId,
                conversationId = invocation.ConversationId,
                toolInvocationId = invocation.Id,
                toolName = invocation.ToolName,
                toolContractVersion = ToolContracts.Tools,
                targetContext = TargetContexts.Scheduling,
                arguments,
                refusalCode = code,
            }
        );
    }

    /// <summary>A refused attempt is an audit record only: it is never shown as a preview and never confirmed.</summary>
    public static bool IsRefused(ToolInvocation invocation)
    {
        return invocation.Preview is { } text
            && text.Contains($"\"{PreviewSchemas.Refused}\"", StringComparison.Ordinal);
    }

    public static JsonElement Read(ToolInvocation invocation)
    {
        return Wire.Read<JsonElement>(invocation.Preview!);
    }

    /// <summary>The sign-in identity the action was prepared for.</summary>
    public static Guid ActorIdentityId(ToolInvocation invocation)
    {
        return Read(invocation).GetProperty(ActorIdentityField).GetGuid();
    }

    /// <summary>
    /// Whether the owner would prepare the same action now: the same values, shown the same way, on the same state of
    /// the data. If not, what the person saw is out of date.
    /// </summary>
    public static bool Matches(ToolInvocation invocation, OwnerPreview current)
    {
        var saved = Read(invocation);
        return current.PreviewVersion == saved.GetProperty(OwnerPreviewVersionField).GetString()
            && CanonicalJson.Hash(current.Arguments) == CanonicalJson.Hash(saved.GetProperty(ArgumentsField))
            && CanonicalJson.Hash(current.SourceRevisions)
                == CanonicalJson.Hash(saved.GetProperty(SourceRevisionsField))
            && CanonicalJson.Hash(current.Display) == CanonicalJson.Hash(saved.GetProperty(DisplayedPreviewField));
    }

    /// <summary>
    /// The command exactly as it was stored with the action. Nothing of it is taken from the current request, so
    /// what is carried out is what was confirmed. An action of a conversation that only shows previews has none.
    /// </summary>
    public static LessonAction FrozenAction(ToolInvocation invocation)
    {
        var saved = Read(invocation);
        if (
            !saved.TryGetProperty(ExecutionProfileField, out var profile)
            || profile.GetString() != ExecutionProfiles.ConfirmedLessonActions
        )
        {
            throw new ConflictException(FailureReasons.PreviewOnly);
        }

        var binding = new LessonActionBinding(
            invocation.SchoolId,
            invocation.ConversationId,
            invocation.Id,
            invocation.OperationId,
            saved.GetProperty(ActorIdentityField).GetGuid(),
            saved.GetProperty(ActorUserField).GetGuid(),
            saved.GetProperty(ActorSessionField).GetGuid(),
            saved.GetProperty(KindField).GetString()!,
            invocation.ActionDigest!,
            saved.GetProperty(CommandDigestField).GetString()!
        );
        var action = new LessonAction(
            binding,
            saved.GetProperty(ArgumentsField),
            saved.GetProperty(SourceRevisionsField)
        );
        LessonActions.Validate(action);
        return action;
    }

    public static PreviewResponse ToResponse(ToolInvocation invocation)
    {
        var saved = Read(invocation);
        return new(
            invocation.Id,
            invocation.OperationId,
            saved.GetProperty(KindField).GetString()!,
            saved.GetProperty(ArgumentsField),
            saved.GetProperty(DisplayedPreviewField),
            saved.GetProperty(SourceRevisionsField),
            invocation.ActionDigest!,
            invocation.ExpiresAt!.Value,
            invocation.Status.ToString()
        );
    }

    /// <summary>The answer of the owner as it was stored, or the state of the action while there is none.</summary>
    public static LessonActionReceipt ToReceipt(ToolInvocation invocation)
    {
        return invocation.ResultSummary is not null
            ? JsonSerializer.Deserialize<LessonActionReceipt>(invocation.ResultSummary, LessonActions.Json)!
            : new(invocation.OperationId, invocation.Status.ToString(), Code: invocation.ErrorCode);
    }
}
