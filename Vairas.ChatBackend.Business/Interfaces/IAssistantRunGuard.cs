namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>The conditions under which a run may go on; checked again before every step.</summary>
public interface IAssistantRunGuard
{
    /// <summary>Fails when the assistant is switched off, by the emergency switch or in the model configuration.</summary>
    void EnsureModelEnabled();

    /// <summary>The run, if it is still running and its deadline has not passed; called inside a transaction.</summary>
    Task<AssistantRun> LoadRunningAsync(RunScope scope, CancellationToken ct);
}
