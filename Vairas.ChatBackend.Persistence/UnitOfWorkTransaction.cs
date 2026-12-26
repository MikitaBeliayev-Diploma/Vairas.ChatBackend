namespace Vairas.ChatBackend.Persistence;

internal sealed class UnitOfWorkTransaction(ChatDbContext db, IDbContextTransaction transaction)
    : IUnitOfWorkTransaction
{
    public async Task SaveAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        await SaveAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// One request runs several short transactions in a row on the same context. Forgetting the tracked entities here
    /// makes the next transaction read the current rows, and keeps changes of a rolled-back transaction from being
    /// saved by a later one.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        db.ChangeTracker.Clear();
    }
}
