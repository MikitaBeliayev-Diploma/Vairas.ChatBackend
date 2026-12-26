namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Sends one confirmed lesson action to the scheduling service through the tool server, or asks what became of
/// one that was sent before. To carry an action out, the token of the user is exchanged for one that is bound to
/// exactly that action; to ask about an outcome, the service calls with a token of its own.
/// </summary>
public sealed class LessonActionDispatcher(HttpClient http, DelegationClient delegation, McpOptions options)
    : ILessonActionDispatcher
{
    private const string ResolveTool = "resolve_lesson_action";
    private const string ContractVersion = "confirmed-lesson-actions/1";

    /// <summary>A token of the service itself may live for an hour, one exchanged for a user for a minute.</summary>
    private const int LongestOwnTokenSeconds = 3600;

    private const int LongestUserTokenSeconds = 60;

    public Task<LessonActionReceipt> ExecuteAsync(LessonAction action, ChatActor actor, CancellationToken ct)
    {
        return CallAsync(action, actor, ct);
    }

    public Task<LessonActionReceipt> ResolveAsync(LessonAction action, CancellationToken ct)
    {
        return CallAsync(action, null, ct);
    }

    /// <param name="actor">The user who confirmed the action; null when only its outcome is asked for.</param>
    private async Task<LessonActionReceipt> CallAsync(LessonAction action, ChatActor? actor, CancellationToken ct)
    {
        LessonActions.Validate(action);
        // An outcome may be asked for even when the tool server is switched off for users.
        if (actor is not null && !options.Enabled)
        {
            throw new ServiceUnavailableException(FailureReasons.McpDisabled);
        }

        var endpoint = McpConnection.RequireEndpoint(options);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(IntegrationConstants.McpCallDeadline);
        var token = await RequestTokenAsync(action, actor, deadline.Token);
        await using var connection = await McpConnection.OpenAsync(
            http,
            endpoint,
            token,
            Guid.NewGuid().ToString("D"),
            deadline.Token
        );
        var tool = actor is null ? ResolveTool : LessonActions.Tool(action.Binding.Kind);
        await RequireContractAsync(connection.Client, tool, deadline.Token);
        var payload = JsonSerializer.SerializeToElement(action, LessonActions.Json);
        var result = await connection.Client.CallToolAsync(
            tool,
            payload.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value),
            cancellationToken: deadline.Token
        );
        if (
            result.IsError == true
            || result.StructuredContent is not JsonElement structured
            || structured.GetRawText().Length > IntegrationConstants.MaxToolResultSize
        )
        {
            throw new ServiceUnavailableException(FailureReasons.ExecutionOutcomeUnknown);
        }

        return structured.Deserialize<LessonActionReceipt>(LessonActions.Json)
            ?? throw new ServiceUnavailableException(FailureReasons.ExecutionOutcomeUnknown);
    }

    private async Task<string?> RequestTokenAsync(LessonAction action, ChatActor? actor, CancellationToken ct)
    {
        var scope = actor is null ? LessonActions.RecoveryScope : LessonActions.Scope(action.Binding.Kind);
        using var response = actor is null
            ? await delegation.RequestOwnAsync(scope, ct)
            : await delegation.ExchangeAsync(
                actor.UserBearer,
                options.Endpoint,
                scope,
                action.Binding.SchoolId,
                JsonSerializer.Serialize(action.Binding, LessonActions.Json),
                ct
            );
        if (!response.IsSuccessStatusCode)
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var token = document.RootElement;
        if (
            token.GetProperty("token_type").GetString() != SecurityConstants.BearerScheme
            || token.GetProperty("scope").GetString() != scope
            || token.GetProperty("expires_in").GetInt32() is < 1 or > LongestOwnTokenSeconds
        )
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        if (
            actor is not null
            && (
                token.GetProperty("expires_in").GetInt32() > LongestUserTokenSeconds
                || token.GetProperty("issued_token_type").GetString() != DelegationClient.AccessTokenType
            )
        )
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        return token.GetProperty("access_token").GetString();
    }

    /// <summary>
    /// A token of this kind opens exactly one tool. The server has to offer that tool and no other, with the input
    /// and output schema this service was built with, and marked as one that changes data.
    /// </summary>
    private static async Task RequireContractAsync(McpClient client, string tool, CancellationToken ct)
    {
        var catalog = await client.ListToolsAsync(cancellationToken: ct);
        if (
            catalog.Count != 1
            || catalog[0].Name != tool
            || catalog[0].ProtocolTool.Meta?[IntegrationConstants.ToolContractVersionMeta]?.GetValue<string>()
                != ContractVersion
            || catalog[0].ProtocolTool.Annotations?.ReadOnlyHint != false
        )
        {
            throw new ServiceUnavailableException(FailureReasons.McpContractMismatch);
        }

        var offered = catalog[0].ProtocolTool;
        if (
            offered.Meta?[IntegrationConstants.ExecutionProfileMeta]?.GetValue<string>() != LessonActions.Profile
            || LessonActions.Hash(offered.InputSchema) != LessonActions.Hash(LessonActions.InputSchema)
            || offered.OutputSchema is not JsonElement outputSchema
            || LessonActions.Hash(outputSchema) != LessonActions.Hash(LessonActions.OutputSchema)
        )
        {
            throw new ServiceUnavailableException(FailureReasons.McpContractMismatch);
        }
    }
}
