namespace Vairas.ChatBackend.Controllers;

/// <summary>
/// The answer to a request whose route, query, headers or body could not be read. It writes the problem itself
/// because the controllers declare JSON answers, and an object result would be sent as plain JSON.
/// </summary>
public sealed class InvalidRequestResult : IActionResult
{
    public Task ExecuteResultAsync(ActionContext context)
    {
        return context.HttpContext.WriteProblemAsync(
            StatusCodes.Status400BadRequest,
            ApiErrorCodes.ValidationFailed,
            FailureReasons.ValidationFailed.Message,
            context.HttpContext.RequestAborted
        );
    }
}
