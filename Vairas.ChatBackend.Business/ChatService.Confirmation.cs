using System.Text.Json;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Business;

public sealed partial class ChatService
{
    /// <summary>
    /// AC-051 / US-020: an action refused by its owner at preview is still a write attempt. It is stored finished, with the
    /// refusal code and the fingerprint of what was asked, so the school audit shows it; it can never be confirmed.
    /// </summary>
    /// <summary>A write attempt the owner refused at preview: an audit record only, never a preview a person can open or confirm.</summary>
    private static bool RefusedAtPreview(ToolInvocation tool) =>
        tool.Preview is { } text && text.Contains("\"vairas-chat-preview-refused/1\"", StringComparison.Ordinal);

    /// <summary>
    /// AC-050/AC-051: when the owner refuses a prepared action at approval or execution, or it no longer matches what was shown,
    /// the stored attempt ends Rejected with that reason, so the audit names it instead of showing a silent expiry.
    /// </summary>
    private async Task RefuseStored(Guid school, Guid preview, string code, ChatActor actor, CancellationToken ct)
    {
        (actor, var access) = await Admission(school, actor, ct);
        await using var session = await store.OpenAsync(school, actor.UserId, true, ct);
        var tool = await Preview(session, preview, actor, access, ct);
        if (tool.Status is not (InvocationStatus.AwaitingConfirmation or InvocationStatus.Confirmed))
        {
            return;
        }

        tool.Status = InvocationStatus.Rejected;
        tool.ErrorCode = code;
        tool.FinishedAt = After(tool.StartedAt ?? tool.CreatedAt);
        tool.Revision++;
        await session.CommitAsync(ct);
    }

    private async Task RejectedPreview(
        Guid school,
        Guid conversation,
        Guid runId,
        int sequence,
        string name,
        JsonElement arguments,
        string code,
        ChatActor actor,
        CancellationToken ct
    )
    {
        (actor, var access) = await Admission(school, actor, ct);
        await using var session = await store.OpenAsync(school, actor.UserId, true, ct);
        await Conversation(session, conversation, actor, access, ct);
        await CurrentRun(session, conversation, runId, ct);
        var id = Guid.NewGuid();
        var created = Now;
        var envelope = Wire.Element(
            new
            {
                schema = "vairas-chat-preview-refused/1",
                actorIdentityId = actor.IdentityId,
                actorUserId = actor.UserId,
                schoolId = school,
                conversationId = conversation,
                toolInvocationId = id,
                toolName = name,
                toolContractVersion = "chat-tools/1",
                targetContext = "Scheduling",
                arguments,
                refusalCode = code,
            }
        );
        session.Add(
            new ToolInvocation
            {
                Id = id,
                SchoolId = school,
                ConversationId = conversation,
                RunId = runId,
                SequenceNo = sequence,
                ToolName = name,
                Effect = ToolEffect.Write,
                TargetContext = "Scheduling",
                CanonicalArguments = ChatRules.Canonical(arguments),
                Preview = ChatRules.Canonical(envelope),
                ExpectedSourceRevisions = ChatRules.Canonical(Wire.Element(new { })),
                ActionDigest = ChatRules.Hash(envelope),
                ExpiresAt = created.AddSeconds(Options.PreviewSeconds),
                OperationId = Guid.NewGuid(),
                Status = InvocationStatus.Rejected,
                ErrorCode = code,
                CreatedAt = created,
                FinishedAt = After(created),
            }
        );
        Fresh(actor, access);
        await session.CommitAsync(ct);
    }

    private async Task<PreviewResponse> SavePreview(
        Guid school,
        Guid conversation,
        Guid runId,
        int sequence,
        string name,
        JsonElement arguments,
        OwnerPreview owner,
        ChatActor actor,
        CancellationToken ct
    )
    {
        if (
            owner.PreviewVersion != "scheduling-preview/1"
            || owner.Kind != (name == "preview_lesson_booking" ? "Booking" : "Rescheduling")
        )
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerPreviewInvalid);
        }

        _ = ChatRules.Canonical(Wire.Element(owner));
        (actor, var access) = await Admission(school, actor, ct);
        await using var session = await store.OpenAsync(school, actor.UserId, true, ct);
        var conversationRow = await Conversation(session, conversation, actor, access, ct);
        RequireModel();
        await CurrentRun(session, conversation, runId, ct);
        if (
            await session.FindAsync<ToolInvocation>(
                i =>
                    i.ConversationId == conversation
                    && i.Effect == ToolEffect.Write
                    && (i.Status == InvocationStatus.Executing || i.Status == InvocationStatus.Unknown),
                ct
            )
            is not null
        )
        {
            throw new ConflictException(FailureReasons.ExecutionInProgress);
        }

        foreach (
            var old in await session.ListAsync<ToolInvocation>(
                i =>
                    i.ConversationId == conversation
                    && i.Effect == ToolEffect.Write
                    && (i.Status == InvocationStatus.AwaitingConfirmation || i.Status == InvocationStatus.Confirmed),
                ct
            )
        )
        {
            old.Status = InvocationStatus.Cancelled;
            old.ErrorCode = "PREVIEW_SUPERSEDED";
            old.FinishedAt = After(old.StartedAt ?? old.CreatedAt);
            old.Revision++;
        }
        await session.FlushAsync(ct);
        var id = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var expires = Now.AddSeconds(Options.PreviewSeconds);
        var envelope = Wire.Element(
            new
            {
                schema = "vairas-chat-preview-consent/1",
                actorIdentityId = actor.IdentityId,
                actorUserId = actor.UserId,
                schoolId = school,
                conversationId = conversation,
                toolInvocationId = id,
                toolName = name,
                toolContractVersion = "chat-tools/1",
                targetContext = "Scheduling",
                operationId = operation,
                ownerPreviewVersion = owner.PreviewVersion,
                kind = owner.Kind,
                arguments = owner.Arguments,
                sourceRevisions = owner.SourceRevisions,
                displayedPreview = owner.Display,
                expiresAt = expires,
            }
        );
        if (
            conversationRow.ExecutionProfile
            == Vairas.ChatBackend.Business.Security.ConfirmedActions.LessonActions.Profile
        )
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(envelope.GetRawText())!.AsObject();
            node["schema"] = "vairas-chat-confirmed-lesson-action/1";
            node["executionProfile"] = conversationRow.ExecutionProfile;
            node["actorSessionId"] = actor.SessionId;
            node["commandDigest"] = Vairas.ChatBackend.Business.Security.ConfirmedActions.LessonActions.Digest(
                owner.Kind,
                owner.Arguments,
                owner.SourceRevisions
            );
            envelope = Wire.Element(node);
        }
        var tool = new ToolInvocation
        {
            Id = id,
            SchoolId = school,
            ConversationId = conversation,
            RunId = runId,
            SequenceNo = sequence,
            ToolName = name,
            Effect = ToolEffect.Write,
            TargetContext = "Scheduling",
            CanonicalArguments = ChatRules.Canonical(arguments),
            Preview = ChatRules.Canonical(envelope),
            ExpectedSourceRevisions = ChatRules.Canonical(owner.SourceRevisions),
            ActionDigest = ChatRules.Hash(envelope),
            ExpiresAt = expires,
            OperationId = operation,
            Status = InvocationStatus.AwaitingConfirmation,
            CreatedAt = Now,
        };
        session.Add(tool);
        Fresh(actor, access);
        await session.CommitAsync(ct);
        return PreviewDto(tool);
    }

    private static PreviewResponse PreviewDto(ToolInvocation tool)
    {
        var saved = Wire.Read<JsonElement>(tool.Preview!);
        return new(
            tool.Id,
            tool.OperationId,
            saved.GetProperty("kind").GetString()!,
            saved.GetProperty("arguments"),
            saved.GetProperty("displayedPreview"),
            saved.GetProperty("sourceRevisions"),
            tool.ActionDigest!,
            tool.ExpiresAt!.Value,
            tool.Status.ToString()
        );
    }

    private async Task<ToolInvocation> Preview(
        IChatSession session,
        Guid preview,
        ChatActor actor,
        SchoolAccess access,
        CancellationToken ct
    )
    {
        var tool = await session.FindAsync<ToolInvocation>(i => i.Id == preview && i.Effect == ToolEffect.Write, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        await Conversation(session, tool.ConversationId, actor, access, ct);
        if (RefusedAtPreview(tool))
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        if (tool.ExpiresAt <= Now && tool.Status is InvocationStatus.AwaitingConfirmation or InvocationStatus.Confirmed)
        {
            tool.Status = InvocationStatus.Expired;
            tool.FinishedAt = After(tool.StartedAt ?? tool.CreatedAt);
            tool.Revision++;
        }
        return tool;
    }

    public async Task<PreviewResponse> PreviewAsync(Guid school, Guid preview, ChatActor actor, CancellationToken ct)
    {
        (actor, var access) = await Admission(school, actor, ct);
        await using var session = await store.OpenAsync(school, actor.UserId, true, ct);
        var tool = await Preview(session, preview, actor, access, ct);
        Fresh(actor, access);
        await session.CommitAsync(ct);
        return PreviewDto(tool);
    }

    public async Task<ApprovalResponse> ApproveAsync(
        Guid school,
        Guid preview,
        ApprovalRequest request,
        Guid operation,
        ChatActor actor,
        CancellationToken ct
    )
    {
        if (!request.Approved || request.OperationId != operation || operation == Guid.Empty)
        {
            throw new BadRequestException(FailureReasons.ExactApprovalRequired);
        }

        (actor, var access) = await Admission(school, actor, ct);
        ToolInvocation snapshot;
        await using (var read = await store.OpenAsync(school, actor.UserId, true, ct))
        {
            snapshot = await Preview(read, preview, actor, access, ct);
            if (
                snapshot.OperationId != operation
                || snapshot.ActionDigest != request.ArgumentsFingerprint
                || Wire.Read<JsonElement>(snapshot.Preview!).GetProperty("actorIdentityId").GetGuid()
                    != actor.IdentityId
            )
            {
                throw new ConflictException(FailureReasons.ConfirmationMismatch);
            }

            var prior = await read.FindAsync<ActionConfirmation>(
                c => c.InvocationId == preview && c.ConversationId == snapshot.ConversationId,
                ct
            );
            if (prior is not null)
            {
                await read.CommitAsync(ct);
                return new(preview, preview, operation, prior.ConfirmedAt, snapshot.ExpiresAt!.Value);
            }
            if (snapshot.Status != InvocationStatus.AwaitingConfirmation)
            {
                throw new ConflictException(FailureReasons.PreviewNotConfirmable);
            }

            await read.CommitAsync(ct);
        }
        OwnerPreview current;
        try
        {
            current = await owners.PreviewAsync(
                snapshot.ToolName,
                Wire.Read<JsonElement>(snapshot.CanonicalArguments),
                school,
                actor,
                ct
            );
        }
        catch (VairasBaseException refused) when (Explainable(refused))
        {
            await RefuseStored(school, preview, refused.Reason.Code, actor, ct);
            throw;
        }
        var saved = Wire.Read<JsonElement>(snapshot.Preview!);
        if (
            current.PreviewVersion != saved.GetProperty("ownerPreviewVersion").GetString()
            || ChatRules.Hash(current.Arguments) != ChatRules.Hash(saved.GetProperty("arguments"))
            || ChatRules.Hash(current.SourceRevisions) != ChatRules.Hash(saved.GetProperty("sourceRevisions"))
            || ChatRules.Hash(current.Display) != ChatRules.Hash(saved.GetProperty("displayedPreview"))
        )
        {
            await RefuseStored(school, preview, "PREVIEW_STALE", actor, ct);
            throw new ConflictException(FailureReasons.PreviewStale);
        }
        (actor, access) = await Admission(school, actor, ct);
        await using var session = await store.OpenAsync(school, actor.UserId, true, ct);
        var tool = await Preview(session, preview, actor, access, ct);
        var confirmation = await session.FindAsync<ActionConfirmation>(
            c => c.InvocationId == preview && c.ConversationId == tool.ConversationId,
            ct
        );
        if (confirmation is not null)
        {
            return new(preview, preview, operation, confirmation.ConfirmedAt, tool.ExpiresAt!.Value);
        }

        if (
            tool.Status != InvocationStatus.AwaitingConfirmation
            || tool.Revision != snapshot.Revision
            || ChatRules.Hash(Wire.Read<JsonElement>(tool.Preview!)) != request.ArgumentsFingerprint
        )
        {
            throw new ConflictException(FailureReasons.PreviewNotConfirmable);
        }

        confirmation = new()
        {
            SchoolId = school,
            ConversationId = tool.ConversationId,
            InvocationId = preview,
            ConfirmedByUserId = actor.UserId,
            ConfirmedDigest = tool.ActionDigest!,
            ConfirmedAt = Now,
        };
        session.Add(confirmation);
        await session.FlushAsync(ct);
        tool.Status = InvocationStatus.Confirmed;
        tool.Revision++;
        Fresh(actor, access);
        await session.CommitAsync(ct);
        return new(preview, preview, operation, confirmation.ConfirmedAt, tool.ExpiresAt!.Value);
    }
}
