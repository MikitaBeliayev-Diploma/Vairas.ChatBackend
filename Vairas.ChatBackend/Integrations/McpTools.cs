using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Configuration.Options;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Integrations;

public sealed class McpTools(
    IHttpClientFactory clients,
    DependencyOptions dependencies,
    McpOptions options,
    IHttpContextAccessor context
) : IMcpTools
{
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

        if (
            !Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != "https"
            || endpoint.UserInfo.Length != 0
            || endpoint.Query.Length != 0
            || endpoint.Fragment.Length != 0
        )
        {
            throw new ServiceUnavailableException(FailureReasons.McpConfigurationInvalid);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            const string grant = "urn:ietf:params:oauth:grant-type:token-exchange";
            const string type = "urn:ietf:params:oauth:token-type:access_token";
            var scopes = "mcp.context.read mcp." + name;
            using var tokenRequest = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri(new Uri(dependencies.AuthBaseUrl), "connect/token")
            )
            {
                Content = new FormUrlEncodedContent(
                    new Dictionary<string, string>
                    {
                        ["grant_type"] = grant,
                        ["client_id"] = dependencies.ClientId,
                        ["client_secret"] = dependencies.ClientSecret,
                        ["subject_token"] = actor.UserBearer,
                        ["subject_token_type"] = type,
                        ["resource"] = options.Endpoint,
                        ["scope"] = scopes,
                        ["school_id"] = school.ToString("D"),
                    }
                ),
            };
            using var tokenResponse = await clients.CreateClient("owners").SendAsync(tokenRequest, deadline.Token);
            if (!tokenResponse.IsSuccessStatusCode)
            {
                throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
            }

            var token = await tokenResponse.Content.ReadFromJsonAsync<TokenReply>(cancellationToken: deadline.Token);
            if (
                token is null
                || string.IsNullOrWhiteSpace(token.AccessToken)
                || token.TokenType != "Bearer"
                || token.IssuedTokenType != type
                || token.ExpiresIn is < 1 or > 60
                || !scopes.Split(' ').Order().SequenceEqual(token.Scope.Split(' ').Order())
            )
            {
                throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
            }

            using var http = clients.CreateClient("mcp");
            await using var transport = new HttpClientTransport(
                new()
                {
                    Endpoint = endpoint,
                    EnableStandaloneGetStream = false,
                    AdditionalHeaders = new Dictionary<string, string>
                    {
                        ["Authorization"] = "Bearer " + token.AccessToken,
                        ["X-Correlation-ID"] = context.HttpContext?.Items["CorrelationId"]?.ToString()
                            ?? Guid.NewGuid().ToString("D"),
                    },
                },
                http,
                ownsHttpClient: false
            );
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: deadline.Token);
            var catalog = await client.ListToolsAsync(cancellationToken: deadline.Token);
            if (
                catalog.Count != ToolCatalog.All.Count
                || catalog.Select(t => t.Name).Distinct(StringComparer.Ordinal).Count() != catalog.Count
            )
            {
                throw new ServiceUnavailableException(FailureReasons.McpContractMismatch);
            }

            foreach (var item in catalog)
            {
                var expected = ToolCatalog.All.SingleOrDefault(t => t.Name == item.Name);
                if (
                    expected is null
                    || CanonicalJson.Hash(expected.Schema) != CanonicalJson.Hash(item.ProtocolTool.InputSchema)
                    || item.ProtocolTool.Meta?["toolContractVersion"]?.GetValue<string>() != "chat-tools/1"
                    || item.ProtocolTool.Meta?["executionProfile"]?.GetValue<string>() != "PreviewOnlyV1"
                    || item.ProtocolTool.Annotations?.ReadOnlyHint != true
                    || item.ProtocolTool.OutputSchema is not JsonElement outputSchema
                    || CanonicalJson.Hash(outputSchema) != CanonicalJson.Hash(OutputContracts.Schema(item.Name))
                )
                {
                    throw new ServiceUnavailableException(FailureReasons.McpContractMismatch);
                }
            }
            var result = await client.CallToolAsync(
                name,
                arguments.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value),
                cancellationToken: deadline.Token
            );
            if (result.IsError == true)
            {
                var code = "MCP_TOOL_REJECTED";
                var text = result
                    .Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>()
                    .FirstOrDefault()
                    ?.Text;
                if (text is not null && text.Length <= 1024)
                {
                    using var error = JsonDocument.Parse(text);
                    var candidate = error.RootElement.GetProperty("code").GetString();
                    if (
                        candidate is not null
                        && System.Text.RegularExpressions.Regex.IsMatch(candidate, "^[A-Z_]{1,64}$")
                    )
                    {
                        code = candidate;
                    }
                    // The owner's own stable code explains a business refusal; it replaces the generic one only for refusals.
                    if (
                        code is "OWNER_CONFLICT" or "OWNER_INPUT_REJECTED"
                        && error.RootElement.TryGetProperty("ownerCode", out var owner)
                        && owner.ValueKind == JsonValueKind.String
                        && System.Text.RegularExpressions.Regex.IsMatch(owner.GetString()!, "^[A-Z][A-Z_]{2,63}$")
                    )
                    {
                        throw code == "OWNER_CONFLICT"
                            ? new ConflictException(FailureReasons.OfOwner(owner.GetString()!))
                            : new UnprocessableEntityException(FailureReasons.OfOwner(owner.GetString()!));
                    }
                }
                throw code switch
                {
                    "RESOURCE_NOT_AVAILABLE" => new NotFoundException(FailureReasons.ResourceNotAvailable),
                    "SESSION_INVALID" => new UnauthorizedException(FailureReasons.SessionInvalid),
                    "PROFILE_INACTIVE" => new ForbiddenException(FailureReasons.ProfileInactive),
                    "OWNER_CONFLICT" => new ConflictException(FailureReasons.OwnerConflict),
                    "OWNER_INPUT_REJECTED" => new UnprocessableEntityException(FailureReasons.OwnerInputRejected),
                    _ => new ServiceUnavailableException(FailureReasons.OfToolServer(code)),
                };
            }
            if (
                result.StructuredContent is not JsonElement structured
                || structured.ValueKind != JsonValueKind.Object
                || !OutputContracts.Valid(name, structured)
                || System.Text.Encoding.UTF8.GetByteCount(structured.GetRawText()) > 32768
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
            when (e
                    is HttpRequestException
                        or JsonException
                        or InvalidOperationException
                        or ModelContextProtocol.McpException
            )
        {
            throw new ServiceUnavailableException(FailureReasons.McpUnavailable);
        }
    }

    private sealed record TokenReply(
        [property: System.Text.Json.Serialization.JsonPropertyName("access_token")] string AccessToken,
        [property: System.Text.Json.Serialization.JsonPropertyName("issued_token_type")] string IssuedTokenType,
        [property: System.Text.Json.Serialization.JsonPropertyName("token_type")] string TokenType,
        [property: System.Text.Json.Serialization.JsonPropertyName("expires_in")] int ExpiresIn,
        string Scope
    );
}
