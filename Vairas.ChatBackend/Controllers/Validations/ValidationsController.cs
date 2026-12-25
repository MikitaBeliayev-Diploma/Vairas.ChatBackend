namespace Vairas.ChatBackend.Controllers.Validations;

/// <summary>What other Vairas services ask the chat service about a confirmation. Callers are workloads, not people.</summary>
[Route("internal/v1/chat")]
public sealed class ValidationsController(ILessonExecutionService executions, IAuditService audit)
    : VairasApiBaseController
{
    [HttpPost("lesson-authorizations/validate", Name = "authorizeExactChatLessonAction")]
    [Authorize(Policy = AuthorizationPolicies.LessonAuthorize)]
    [Tags(ApiConstants.ServiceTag)]
    public async Task<ActionResult<LessonAuthorization>> AuthorizeLessonAction(
        LessonAuthorizationQuery request,
        CancellationToken ct
    )
    {
        return Ok(await executions.AuthorizeAsync(request, ct));
    }

    [HttpPost("confirmations/validate", Name = "queryRecordedChatConfirmation")]
    [Authorize(Policy = AuthorizationPolicies.ConfirmationRead)]
    [Tags(ApiConstants.InternalTag)]
    public async Task<ActionResult<ConfirmationEvidence>> FindConfirmation(
        ConfirmationQuery request,
        CancellationToken ct
    )
    {
        var evidence = await audit.FindConfirmationAsync(request.ToClaim(), ct);
        return Ok(evidence.ToResponse());
    }
}
