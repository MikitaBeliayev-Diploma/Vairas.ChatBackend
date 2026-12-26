namespace Vairas.ChatBackend.Controllers.Audit;

[Authorize(Policy = AuthorizationPolicies.User)]
[Route("api/v1/schools/{schoolId:guid}/assistant-audit")]
[Tags(ApiConstants.ChatTag)]
public sealed class AssistantAuditController(IAuditService audit) : VairasApiBaseController
{
    [HttpGet(Name = "getAssistantAudit")]
    public async Task<ActionResult<IReadOnlyList<AuditEntry>>> List(
        Guid schoolId,
        int? limit,
        DateTimeOffset? before,
        Guid? beforeOperationId,
        string? outcome,
        string? tool,
        Guid? operationId,
        CancellationToken ct
    )
    {
        var entries = await audit.ListAsync(
            schoolId,
            limit ?? ApiConstants.DefaultPageSize,
            GetActor(),
            ct,
            new(before, outcome, tool, operationId, beforeOperationId)
        );
        return Ok(entries.Select(entry => entry.ToResponse()).ToArray());
    }
}
