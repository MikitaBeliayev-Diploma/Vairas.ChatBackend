namespace Vairas.ChatBackend.Middleware;

/// <summary>Refuses plain HTTP from another machine. Health probes are answered on any transport.</summary>
public sealed class TransportSecurityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http)
    {
        var remote = http.Connection.RemoteIpAddress;
        if (
            !http.Request.IsHttps
            && !http.Request.Path.StartsWithSegments(ApiConstants.HealthPathPrefix)
            && (remote is null || !IPAddress.IsLoopback(remote))
        )
        {
            await http.WriteProblemAsync(
                StatusCodes.Status403Forbidden,
                ApiErrorCodes.TlsRequired,
                ApiConstants.RequestNotCompletedTitle
            );
            return;
        }

        await next(http);
    }
}
