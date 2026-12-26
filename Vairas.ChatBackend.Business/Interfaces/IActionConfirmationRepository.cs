namespace Vairas.ChatBackend.Business.Interfaces;

public interface IActionConfirmationRepository
{
    /// <summary>The confirmation of the action; an action has at most one and it never changes.</summary>
    Task<ActionConfirmation?> FindAsync(Guid schoolId, Guid invocationId, CancellationToken ct);

    void Add(ActionConfirmation confirmation);
}
