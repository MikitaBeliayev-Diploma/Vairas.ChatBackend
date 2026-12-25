namespace Vairas.ChatBackend.Business.Services;

public sealed class AssistantRunGuard(
    IAssistantRunRepository runs,
    IModelAdapter model,
    IChatSettings settings,
    TimeProvider clock
) : IAssistantRunGuard
{
    public void EnsureModelEnabled()
    {
        if (settings.Current.EmergencyDisabled || !model.Enabled)
        {
            throw new ServiceUnavailableException(FailureReasons.ModelDisabled);
        }
    }

    public async Task<AssistantRun> LoadRunningAsync(RunScope scope, CancellationToken ct)
    {
        var run = await runs.FindAsync(scope.SchoolId, scope.ConversationId, scope.RunId, ct)
            ?? throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        if (run.Status != RunStatus.Running || run.DeadlineAt <= StoredTime.Now(clock))
        {
            throw new ConflictException(FailureReasons.RunClosed);
        }

        return run;
    }
}
