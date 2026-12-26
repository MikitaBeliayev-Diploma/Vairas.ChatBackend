namespace Vairas.ChatBackend.Middleware;

/// <summary>
/// Gives every request one correlation ID: the one the caller sent, if it is well formed, or a new one. The ID is
/// returned in the response header, written into every problem body and attached to every log line of the request.
/// </summary>
public sealed partial class CorrelationMiddleware(RequestDelegate next, ILogger<CorrelationMiddleware> logger)
{
    /// <summary>Under this name the ID is kept for the request and written to the log scope.</summary>
    public const string ItemKey = "CorrelationId";

    public static string GetId(HttpContext http)
    {
        return (string?)http.Items[ItemKey] ?? http.TraceIdentifier;
    }

    /// <summary>
    /// The ID sent with a call to another service: that of the request being served, or a new one when the call is
    /// made outside a request, as the recovery worker does.
    /// </summary>
    public static string GetOutgoingId(HttpContext? http)
    {
        return http?.Items[ItemKey]?.ToString() ?? Guid.NewGuid().ToString("D");
    }

    public async Task InvokeAsync(HttpContext http)
    {
        var supplied = http.Request.Headers[ApiConstants.CorrelationIdHeader];
        var id =
            supplied.Count == 1 && WellFormedId().IsMatch(supplied[0]!) ? supplied[0]! : Guid.NewGuid().ToString("D");
        http.Items[ItemKey] = id;
        // Set when the response starts: the exception handler clears the headers of a failed request before it answers.
        http.Response.OnStarting(() =>
        {
            http.Response.Headers[ApiConstants.CorrelationIdHeader] = id;
            return Task.CompletedTask;
        });
        using (logger.BeginScope(new Dictionary<string, object> { [ItemKey] = id }))
        {
            await next(http);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex WellFormedId();
}
