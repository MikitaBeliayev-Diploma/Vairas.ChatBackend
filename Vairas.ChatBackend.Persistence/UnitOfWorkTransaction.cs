namespace Vairas.ChatBackend.Persistence;

internal sealed class UnitOfWorkTransaction(ChatDbContext db, IDbContextTransaction transaction)
    : IUnitOfWorkTransaction
{
    private const string UniqueViolation = "23505";

    /// <summary>
    /// An idempotency key belongs to one request of a person, in whichever school it was used. Row-level security
    /// hides the other schools, so the service cannot look for the key there first: the unique index is the only
    /// place where such a reuse shows, and it is reported as what it is.
    /// </summary>
    public async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            throw new ConflictException(FailureReasons.IdempotencyKeyReused, exception);
        }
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
