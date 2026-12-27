namespace Vairas.ChatBackend.Middleware;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        // A client that went away is not a server failure; there is nobody to answer.
        if (exception is OperationCanceledException && http.RequestAborted.IsCancellationRequested)
        {
            logger.LogInformation("Request canceled by the client");
            return true;
        }

        var (status, code, title) = exception switch
        {
            VairasBaseException refusal => (refusal.ToStatusCode(), refusal.ToErrorCode(), refusal.Message),
            BadHttpRequestException unreadable => (
                unreadable.StatusCode,
                ApiErrorCodes.ValidationFailed,
                FailureReasons.ValidationFailed.Message
            ),
            _ => (
                StatusCodes.Status500InternalServerError,
                ApiErrorCodes.InternalError,
                ApiConstants.RequestNotCompletedTitle
            ),
        };

        // The whole exception goes to the log; the client only ever sees the status, the code and the title. The text
        // of a conversation cannot arrive here inside an exception: a failed model call is closed by the run with a
        // fixed reason, and the model adapter logs only the type of the failure.
        logger.Log(
            status >= StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Warning,
            exception,
            "Request failed: {Code}, reason {Reason}, correlation {CorrelationId}",
            code,
            (exception as VairasBaseException)?.Reason.Code,
            CorrelationMiddleware.GetId(http)
        );
        await http.WriteProblemAsync(status, code, title, ct, (exception as VairasBaseException)?.Reason.Code);
        return true;
    }
}
