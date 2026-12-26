namespace Vairas.ChatBackend.Controllers.Messages;

[Authorize(Policy = AuthorizationPolicies.User)]
[Route("api/v1/chat/sessions/{sessionId:guid}")]
[Tags(ApiConstants.ChatTag)]
public sealed class MessagesController(IConversationService conversations, IMessageService messages)
    : VairasApiBaseController
{
    [HttpGet("messages", Name = "getChatHistory")]
    public async Task<ActionResult<IReadOnlyList<MessageResponse>>> History(
        [FromQuery, BindRequired] Guid schoolId,
        Guid sessionId,
        long? after,
        int? limit,
        CancellationToken ct
    )
    {
        var history = await conversations.HistoryAsync(
            schoolId,
            sessionId,
            after ?? 0,
            limit ?? ApiConstants.DefaultPageSize,
            GetActor(),
            ct
        );
        return Ok(history.Select(message => message.ToResponse()).ToArray());
    }

    [HttpPost("messages", Name = "sendChatMessage")]
    [EnableRateLimiting(AuthorizationPolicies.MessageRateLimit)]
    public async Task<ActionResult<ChatReply>> Send(
        [FromQuery, BindRequired] Guid schoolId,
        Guid sessionId,
        SendMessageRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader), BindRequired] Guid operation,
        CancellationToken ct
    )
    {
        var reply = await messages.SendAsync(schoolId, sessionId, request.ToCommand(), operation, GetActor(), ct);
        return Ok(reply.ToResponse());
    }

    [HttpGet("runs/{runId:guid}", Name = "getAssistantRun")]
    public async Task<ActionResult<RunResponse>> GetRun(
        [FromQuery, BindRequired] Guid schoolId,
        Guid sessionId,
        Guid runId,
        CancellationToken ct
    )
    {
        var run = await messages.GetRunAsync(schoolId, sessionId, runId, GetActor(), ct);
        return Ok(run.ToResponse());
    }
}
