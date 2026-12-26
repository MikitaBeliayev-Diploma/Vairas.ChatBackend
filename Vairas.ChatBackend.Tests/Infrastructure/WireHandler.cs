namespace Vairas.ChatBackend.Tests.Infrastructure;

/// <summary>
/// The far end of an HTTP client in a test of an adapter: every request is answered by the function of the test,
/// and the requests are counted.
/// </summary>
public sealed class WireHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public int Count { get; private set; }

    /// <summary>A JSON reply with the given status.</summary>
    public static HttpResponseMessage Reply(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Count++;
        return respond(request);
    }
}
