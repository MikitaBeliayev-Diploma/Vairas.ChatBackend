namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Calls one tool of the tool server for a user: a tool that reads or one that prepares a preview. Every call gets
/// a token of its own, limited to that tool and that school, and the catalogue of the server is compared with the
/// contract of this service before the tool is called.
/// </summary>
public sealed partial class McpTools(
    HttpClient http,
    DelegationClient delegation,
    McpOptions options,
    IHttpContextAccessor context
) : IMcpTools
{
    private const string ContextScope = "mcp.context.read";
    private const string ToolScopePrefix = "mcp.";

    /// <summary>A token exchanged for a user is accepted only if it lives for a minute at most.</summary>
    private const int LongestTokenSeconds = 60;

    /// <summary>The text of an error is read as JSON only when it is this short.</summary>
    private const int MaxErrorTextLength = 1024;

    // The codes the tool server reports an error with.
    private const string RejectedCode = "MCP_TOOL_REJECTED";
    private const string ResourceNotAvailableCode = "RESOURCE_NOT_AVAILABLE";
    private const string SessionInvalidCode = "SESSION_INVALID";
    private const string ProfileInactiveCode = "PROFILE_INACTIVE";
    private const string OwnerConflictCode = "OWNER_CONFLICT";
    private const string OwnerInputRejectedCode = "OWNER_INPUT_REJECTED";

    public async Task<JsonElement> CallAsync(
        string name,
        JsonElement arguments,
        Guid school,
        ChatActor actor,
        CancellationToken ct
    )
    {
        _ = ToolCatalog.Definition(name);
        arguments = ToolCatalog.Normalize(name, arguments, school);
        if (!options.Enabled)
        {
            throw new ServiceUnavailableException(FailureReasons.McpDisabled);
        }

        var endpoint = McpConnection.RequireEndpoint(options);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(IntegrationConstants.McpCallDeadline);
        try
        {
            var token = await RequestTokenAsync(name, school, actor, deadline.Token);
            await using var connection = await McpConnection.OpenAsync(
                http,
                endpoint,
                token,
                CorrelationMiddleware.GetOutgoingId(context.HttpContext),
                deadline.Token
            );
            await RequireContractAsync(connection.Client, deadline.Token);
            var result = await connection.Client.CallToolAsync(
                name,
                arguments.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value),
                cancellationToken: deadline.Token
            );
            if (result.IsError == true)
            {
                throw ToRefusal(result);
            }

            if (
                result.StructuredContent is not JsonElement structured
                || structured.ValueKind != JsonValueKind.Object
                || !OutputContracts.Valid(name, structured)
                || Encoding.UTF8.GetByteCount(structured.GetRawText()) > IntegrationConstants.MaxToolResultSize
            )
            {
                throw new ServiceUnavailableException(FailureReasons.McpResponseInvalid);
            }

            return structured.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ServiceUnavailableException(FailureReasons.McpTimeout);
        }
        catch (Exception e)
            when (e is HttpRequestException or JsonException or InvalidOperationException or McpException)
        {
            throw new ServiceUnavailableException(FailureReasons.McpUnavailable);
        }
    }

    /// <summary>
    /// Exchanges the token of the user for one that names this tool and this school. The reply is accepted only
    /// when it grants exactly what was asked for and no longer than a minute.
    /// </summary>
    private async Task<string> RequestTokenAsync(string tool, Guid school, ChatActor actor, CancellationToken ct)
    {
        var scopes = $"{ContextScope} {ToolScopePrefix}{tool}";
        using var response = await delegation.ExchangeAsync(
            actor.UserBearer,
            options.Endpoint,
            scopes,
            school,
            null,
            ct
        );
        if (!response.IsSuccessStatusCode)
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        var token = await response.Content.ReadFromJsonAsync<DelegatedTokenResponse>(cancellationToken: ct);
        if (
            token is null
            || string.IsNullOrWhiteSpace(token.AccessToken)
            || token.TokenType != SecurityConstants.BearerScheme
            || token.IssuedTokenType != DelegationClient.AccessTokenType
            || token.ExpiresIn is < 1 or > LongestTokenSeconds
            || !scopes.Split(' ').Order().SequenceEqual(token.Scope.Split(' ').Order())
        )
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        return token.AccessToken;
    }

    /// <summary>
    /// The server has to offer exactly the tools of this service, each with the same input and output schema, the
    /// same contract version and marked as changing nothing. Otherwise the two sides disagree about what a tool
    /// does, and no tool is called.
    /// </summary>
    private static async Task RequireContractAsync(McpClient client, CancellationToken ct)
    {
        var catalog = await client.ListToolsAsync(cancellationToken: ct);
        if (
            catalog.Count != ToolCatalog.All.Count
            || catalog.Select(t => t.Name).Distinct(StringComparer.Ordinal).Count() != catalog.Count
            || !catalog.All(MatchesContract)
        )
        {
            throw new ServiceUnavailableException(FailureReasons.McpContractMismatch);
        }
    }

    private static bool MatchesContract(McpClientTool offered)
    {
        var expected = ToolCatalog.All.SingleOrDefault(t => t.Name == offered.Name);
        var tool = offered.ProtocolTool;
        return expected is not null
            && CanonicalJson.Hash(expected.Schema) == CanonicalJson.Hash(tool.InputSchema)
            && tool.Meta?[IntegrationConstants.ToolContractVersionMeta]?.GetValue<string>() == ToolContracts.Tools
            && tool.Meta?[IntegrationConstants.ExecutionProfileMeta]?.GetValue<string>()
                == ExecutionProfiles.PreviewOnly
            && tool.Annotations?.ReadOnlyHint == true
            && tool.OutputSchema is JsonElement outputSchema
            && CanonicalJson.Hash(outputSchema) == CanonicalJson.Hash(OutputContracts.Schema(offered.Name));
    }

    /// <summary>
    /// Turns the error of a tool into the refusal of its kind. The tool server sends its own code; the text it
    /// sends with it is not passed on.
    /// </summary>
    private static VairasBaseException ToRefusal(CallToolResult result)
    {
        var code = RejectedCode;
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;
        if (text is not null && text.Length <= MaxErrorTextLength)
        {
            using var error = JsonDocument.Parse(text);
            var candidate = error.RootElement.GetProperty("code").GetString();
            if (candidate is not null && ToolServerCode().IsMatch(candidate))
            {
                code = candidate;
            }

            // The owner's own stable code explains a business refusal; it replaces the generic one only for refusals.
            if (
                code is OwnerConflictCode or OwnerInputRejectedCode
                && error.RootElement.TryGetProperty("ownerCode", out var owner)
                && owner.ValueKind == JsonValueKind.String
                && OwnerCode().IsMatch(owner.GetString()!)
            )
            {
                var reason = FailureReasons.OfOwner(owner.GetString()!);
                return code == OwnerConflictCode
                    ? new ConflictException(reason)
                    : new UnprocessableEntityException(reason);
            }
        }

        return code switch
        {
            ResourceNotAvailableCode => new NotFoundException(FailureReasons.ResourceNotAvailable),
            SessionInvalidCode => new UnauthorizedException(FailureReasons.SessionInvalid),
            ProfileInactiveCode => new ForbiddenException(FailureReasons.ProfileInactive),
            OwnerConflictCode => new ConflictException(FailureReasons.OwnerConflict),
            OwnerInputRejectedCode => new UnprocessableEntityException(FailureReasons.OwnerInputRejected),
            _ => new ServiceUnavailableException(FailureReasons.OfToolServer(code)),
        };
    }

    [GeneratedRegex("^[A-Z_]{1,64}$")]
    private static partial Regex ToolServerCode();

    [GeneratedRegex("^[A-Z][A-Z_]{2,63}$")]
    private static partial Regex OwnerCode();
}
