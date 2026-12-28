namespace Vairas.ChatBackend.Middleware;

/// <summary>Confirmation and execution of an action preview must come from exactly one trusted browser origin.</summary>
public sealed class ConfirmationOriginMiddleware(RequestDelegate next, IOptions<ChatBrowserOptions> browser)
{
    private const string PreviewPathPrefix = "/api/v1/chat/action-previews";
    private const string ConfirmationPathEnd = "/confirmations";
    private const string ExecutionPathEnd = "/executions";

    private readonly ChatBrowserOptions options = browser.Value;

    public async Task InvokeAsync(HttpContext http)
    {
        if (IsDecision(http.Request) && !ComesFromTrustedOrigin(http.Request))
        {
            await http.WriteProblemAsync(
                StatusCodes.Status403Forbidden,
                ApiErrorCodes.TrustedConfirmationOriginRequired,
                ApiConstants.RequestNotCompletedTitle
            );
            return;
        }

        await next(http);
    }

    private static bool IsDecision(HttpRequest request)
    {
        // Routing finds the same action with a slash at the end, so the slash is not part of the comparison.
        var path = request.Path.Value!.TrimEnd('/');
        return HttpMethods.IsPost(request.Method)
            && request.Path.StartsWithSegments(PreviewPathPrefix)
            && (
                path.EndsWith(ConfirmationPathEnd, StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(ExecutionPathEnd, StringComparison.OrdinalIgnoreCase)
            );
    }

    private bool ComesFromTrustedOrigin(HttpRequest request)
    {
        var origin = request.Headers.Origin;
        return origin.Count == 1 && options.BrowserOrigins.Contains(origin[0], StringComparer.Ordinal);
    }
}
