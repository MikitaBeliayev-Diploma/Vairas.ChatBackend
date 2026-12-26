namespace Vairas.ChatBackend.Configuration;

public static class KestrelConfiguration
{
    /// <summary>Chat messages are short text; a larger request body is refused before it is read.</summary>
    private const long MaxRequestBodyBytes = 64 * 1024;

    /// <summary>No server header and a small request body limit.</summary>
    public static IWebHostBuilder AddHardenedKestrel(this IWebHostBuilder webHost)
    {
        return webHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
        });
    }
}
