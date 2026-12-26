namespace Vairas.ChatBackend.Persistence.Repositories;

public sealed class ActionConfirmationRepository(ChatDbContext db) : IActionConfirmationRepository
{
    public Task<ActionConfirmation?> FindAsync(Guid schoolId, Guid invocationId, CancellationToken ct)
    {
        return db.ActionConfirmations.SingleOrDefaultAsync(
            c => c.SchoolId == schoolId && c.InvocationId == invocationId,
            ct
        );
    }

    public void Add(ActionConfirmation confirmation)
    {
        db.ActionConfirmations.Add(confirmation);
    }
}
