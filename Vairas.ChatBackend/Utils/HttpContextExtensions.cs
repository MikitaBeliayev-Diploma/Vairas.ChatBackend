namespace Vairas.ChatBackend.Utils;

public static class HttpContextExtensions
{
    /// <summary>
    /// Writes a problem response in the one format the service uses. Needed outside the exception handler too:
    /// authentication challenges, the rate limit and bare status codes never pass through an exception.
    /// </summary>
    public static Task WriteProblemAsync(
        this HttpContext http,
        int status,
        string code,
        string title,
        CancellationToken ct = default,
        string? reason = null
    )
    {
        // Part of another answer is already on its way; a problem cannot be appended to it.
        if (http.Response.HasStarted)
        {
            http.Abort();
            return Task.CompletedTask;
        }

        http.Response.StatusCode = status;
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Type = ApiConstants.ProblemType,
        };
        problem.Extensions[ApiConstants.ProblemCodeField] = code;
        problem.Extensions[ApiConstants.ProblemCorrelationIdField] = CorrelationMiddleware.GetId(http);
        if (reason is not null)
        {
            problem.Extensions[ApiConstants.ProblemReasonField] = reason;
        }

        problem.Extensions[ApiConstants.ProblemTraceIdField] = Activity.Current?.TraceId.ToString()
            ?? http.TraceIdentifier;
        return http.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: ApiConstants.ProblemContentType,
            cancellationToken: ct
        );
    }
}
