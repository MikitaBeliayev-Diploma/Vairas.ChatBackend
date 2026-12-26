namespace Vairas.ChatBackend.Business.Services;

public sealed class AuditService(IAuditRepository audit, IChatAdmission admission) : IAuditService
{
    public async Task<IReadOnlyList<AuditEntryDto>> ListAsync(
        Guid schoolId,
        int limit,
        ChatActor actor,
        CancellationToken ct,
        AuditFilter? filter = null
    )
    {
        if (limit is < 1 or > ChatLimits.MaxPageSize)
        {
            throw new BadRequestException(FailureReasons.ValidationFailed);
        }

        if (
            filter is { Outcome: { } outcome } && !Enum.GetNames<InvocationStatus>().Contains(outcome)
            || filter is { Tool: { Length: > ChatLimits.ToolNameLength } }
            || filter?.Tool == ""
            || filter?.OperationId == Guid.Empty
        )
        {
            throw new BadRequestException(FailureReasons.ValidationFailed);
        }

        (actor, var access) = await admission.AdmitAsync(schoolId, actor, ct);
        // A person without the right to audit gets the same answer as for a school that does not exist.
        if (!access.Allowed || !access.CanAudit)
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }

        admission.EnsureFresh(actor, access);
        return await audit.ListAsync(schoolId, limit, filter, ct);
    }

    public Task<ConfirmationEvidenceDto> FindConfirmationAsync(ConfirmationClaim query, CancellationToken ct)
    {
        InputRules.RequireId(query.SchoolId);
        InputRules.RequireId(query.SessionId);
        InputRules.RequireId(query.PreviewId);
        InputRules.RequireId(query.IdentityId);
        InputRules.RequireId(query.OperationId);
        if (query.ArgumentsFingerprint is not { Length: ChatLimits.FingerprintLength })
        {
            throw new BadRequestException(FailureReasons.ValidationFailed);
        }

        return audit.FindConfirmationAsync(query, ct);
    }
}
