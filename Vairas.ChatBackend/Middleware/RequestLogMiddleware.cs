namespace Vairas.ChatBackend.Middleware;

/// <summary>Writes one line for every request: the operation, the status it was answered with and how long it took.</summary>
public sealed class RequestLogMiddleware(RequestDelegate next, ILogger<RequestLogMiddleware> logger)
{
    private const string UnmatchedEndpoint = "unmatched";

    public async Task InvokeAsync(HttpContext http)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            await next(http);
        }
        finally
        {
            logger.LogInformation(
                "{Method} {Endpoint} returned {StatusCode} in {ElapsedMs} ms",
                http.Request.Method,
                EndpointName(http),
                http.Response.StatusCode,
                watch.ElapsedMilliseconds
            );
        }
    }

    private static string EndpointName(HttpContext http)
    {
        // The exception handler clears the endpoint of a failed request and keeps it in its own feature.
        var endpoint = http.GetEndpoint() ?? http.Features.Get<IExceptionHandlerFeature>()?.Endpoint;
        return endpoint?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? UnmatchedEndpoint;
    }
}
