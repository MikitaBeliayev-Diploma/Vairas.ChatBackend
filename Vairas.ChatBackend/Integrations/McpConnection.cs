namespace Vairas.ChatBackend.Integrations;

/// <summary>One connection to the tool server, opened for one call with the token of that call and closed after it.</summary>
internal sealed class McpConnection : IAsyncDisposable
{
    private readonly HttpClientTransport transport;

    private McpConnection(HttpClientTransport transport, McpClient client)
    {
        this.transport = transport;
        Client = client;
    }

    public McpClient Client { get; }

    /// <summary>The address of the tool server; refused unless it is an HTTPS address without credentials, query or fragment.</summary>
    public static Uri RequireEndpoint(McpOptions options)
    {
        if (!HttpsOrigin.IsValid(options.Endpoint))
        {
            throw new ServiceUnavailableException(FailureReasons.McpConfigurationInvalid);
        }

        return new Uri(options.Endpoint);
    }

    public static async Task<McpConnection> OpenAsync(
        HttpClient http,
        Uri endpoint,
        string? accessToken,
        string correlationId,
        CancellationToken ct
    )
    {
        var transport = new HttpClientTransport(
            new()
            {
                Endpoint = endpoint,
                EnableStandaloneGetStream = false,
                // The headers belong to this connection only; the HTTP client itself stays as it was.
                AdditionalHeaders = new Dictionary<string, string>
                {
                    [HeaderNames.Authorization] = SecurityConstants.BearerPrefix + accessToken,
                    [ApiConstants.CorrelationIdHeader] = correlationId,
                },
            },
            http,
            ownsHttpClient: false
        );
        try
        {
            return new(transport, await McpClient.CreateAsync(transport, cancellationToken: ct));
        }
        catch
        {
            await transport.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await transport.DisposeAsync();
    }
}
