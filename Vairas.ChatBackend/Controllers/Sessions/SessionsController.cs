namespace Vairas.ChatBackend.Controllers.Sessions;

[Authorize(Policy = AuthorizationPolicies.User)]
[Route("api/v1/chat/sessions")]
[Tags(ApiConstants.ChatTag)]
public sealed class SessionsController(IConversationService conversations) : VairasApiBaseController
{
    [HttpPost(Name = "createChatSession")]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SessionResponse>> Create(
        CreateSessionRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader), BindRequired] Guid operation,
        CancellationToken ct
    )
    {
        var session = await conversations.CreateAsync(request.ToCommand(), operation, GetActor(), ct);
        var response = session.ToResponse();
        return Created($"/api/v1/chat/sessions/{response.SessionId}?schoolId={response.SchoolId}", response);
    }

    [HttpGet(Name = "listChatSessions")]
    public async Task<ActionResult<IReadOnlyList<SessionResponse>>> List(
        [FromQuery, BindRequired] Guid schoolId,
        DateTimeOffset? before,
        Guid? beforeId,
        int? limit,
        CancellationToken ct
    )
    {
        var sessions = await conversations.ListAsync(
            schoolId,
            before,
            limit ?? ApiConstants.DefaultPageSize,
            GetActor(),
            ct,
            beforeId
        );
        return Ok(sessions.Select(session => session.ToResponse()).ToArray());
    }

    [HttpGet("{sessionId:guid}", Name = "getChatSession")]
    public async Task<ActionResult<SessionResponse>> Get(
        [FromQuery, BindRequired] Guid schoolId,
        Guid sessionId,
        CancellationToken ct
    )
    {
        var session = await conversations.GetAsync(schoolId, sessionId, GetActor(), ct);
        return Ok(session.ToResponse());
    }

    [HttpPost("{sessionId:guid}/archive", Name = "archiveChatSession")]
    public async Task<ActionResult<SessionResponse>> Archive(
        [FromQuery, BindRequired] Guid schoolId,
        Guid sessionId,
        ArchiveRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader), BindRequired] Guid operation,
        CancellationToken ct
    )
    {
        var session = await conversations.ArchiveAsync(
            schoolId,
            sessionId,
            request.ToCommand(),
            operation,
            GetActor(),
            ct
        );
        return Ok(session.ToResponse());
    }
}
