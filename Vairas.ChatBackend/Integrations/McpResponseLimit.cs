namespace Vairas.ChatBackend.Integrations;

/// <summary>
/// Reads the whole reply of the tool server before the SDK parses it and refuses one that is larger than the
/// service is ready to keep in memory.
/// </summary>
public sealed class McpResponseLimit : DelegatingHandler
{
    private const int ReadBufferBytes = 8192;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var response = await base.SendAsync(request, ct);
        try
        {
            if (response.Content.Headers.ContentLength > IntegrationConstants.MaxResponseBytes)
            {
                throw new ServiceUnavailableException(FailureReasons.McpResponseTooLarge);
            }

            var replacement = new ByteArrayContent(await ReadLimitedAsync(response, ct));
            foreach (var header in response.Content.Headers)
            {
                // The new content sets its own length.
                if (header.Key != HeaderNames.ContentLength)
                {
                    replacement.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            response.Content.Dispose();
            response.Content = replacement;
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <summary>The declared length may be missing or wrong, so the bytes are counted while they are read.</summary>
    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[ReadBufferBytes];
        for (var length = await stream.ReadAsync(chunk, ct); length != 0; length = await stream.ReadAsync(chunk, ct))
        {
            if (buffer.Length + length > IntegrationConstants.MaxResponseBytes)
            {
                throw new ServiceUnavailableException(FailureReasons.McpResponseTooLarge);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, length), ct);
        }

        return buffer.ToArray();
    }
}
