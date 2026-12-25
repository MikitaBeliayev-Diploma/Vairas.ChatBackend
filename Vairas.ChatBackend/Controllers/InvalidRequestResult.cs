namespace Vairas.ChatBackend.Controllers;

/// <summary>The answer to a request whose route, query, headers or body could not be read.</summary>
public sealed class InvalidRequestResult : IActionResult
{
    public Task ExecuteResultAsync(ActionContext context)
    {
        return Problems.WriteAsync(
            context.HttpContext,
            StatusCodes.Status400BadRequest,
            FailureReasons.ValidationFailed.Code
        );
    }
}
