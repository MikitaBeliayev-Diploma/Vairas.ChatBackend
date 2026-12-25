namespace Vairas.ChatBackend.Controllers.ActionPreviews;

[Authorize(Policy = AuthorizationPolicies.User)]
[Route("api/v1/chat/action-previews/{previewId:guid}")]
[Tags(ApiConstants.ChatTag)]
public sealed class ActionPreviewsController(IActionPreviewService previews, ILessonExecutionService executions)
    : VairasApiBaseController
{
    [HttpGet(Name = "getChatActionPreview")]
    public async Task<ActionResult<PreviewResponse>> Get(
        [FromQuery, BindRequired] Guid schoolId,
        Guid previewId,
        CancellationToken ct
    )
    {
        var preview = await previews.GetAsync(schoolId, previewId, GetActor(), ct);
        return Ok(preview.ToResponse());
    }

    [HttpPost("confirmations", Name = "recordExactChatApproval")]
    public async Task<ActionResult<ApprovalResponse>> Approve(
        [FromQuery, BindRequired] Guid schoolId,
        Guid previewId,
        ApprovalRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader), BindRequired] Guid operation,
        CancellationToken ct
    )
    {
        var approval = await previews.ApproveAsync(schoolId, previewId, request.ToCommand(), operation, GetActor(), ct);
        return Ok(approval.ToResponse());
    }

    /// <remarks>The receipt names its own status: created, repeated, still in progress, or refused by the owner.</remarks>
    [HttpPost("executions", Name = "executeConfirmedChatLessonAction")]
    [ProducesResponseType<LessonActionReceipt>(StatusCodes.Status201Created)]
    [ProducesResponseType<LessonActionReceipt>(StatusCodes.Status200OK)]
    [ProducesResponseType<LessonActionReceipt>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<LessonActionReceipt>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LessonActionReceipt>> Execute(
        [FromQuery, BindRequired] Guid schoolId,
        Guid previewId,
        ApprovalRequest request,
        [FromHeader(Name = ApiConstants.IdempotencyKeyHeader), BindRequired] Guid operation,
        CancellationToken ct
    )
    {
        var receipt = await executions.ExecuteAsync(
            schoolId,
            previewId,
            request.ToCommand(),
            operation,
            GetActor(),
            ct
        );
        return StatusCode(receipt.HttpStatus, receipt);
    }

    [HttpGet("execution", Name = "getChatLessonExecution")]
    public async Task<ActionResult<LessonActionReceipt>> GetExecution(
        [FromQuery, BindRequired] Guid schoolId,
        Guid previewId,
        CancellationToken ct
    )
    {
        return Ok(await executions.GetAsync(schoolId, previewId, GetActor(), ct));
    }
}
