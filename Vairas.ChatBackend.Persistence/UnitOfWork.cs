namespace Vairas.ChatBackend.Persistence;

public sealed class UnitOfWork(ChatDbContext db) : IUnitOfWork
{
    /// <summary>
    /// The four statements below have no equivalent in EF Core, so they stay raw SQL. All of them last until the
    /// transaction ends.
    /// </summary>
    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(
        Guid schoolId,
        Guid userId,
        bool write,
        CancellationToken ct
    )
    {
        InputRules.RequireId(schoolId);
        InputRules.RequireId(userId);
        var school = schoolId.ToString("D");
        var user = userId.ToString("D");
        var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            // Row-level security shows only the conversations of this person in this school; without the two
            // settings no row is visible.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT set_config('vairas.school_id',{school},true), set_config('vairas.user_id',{user},true)",
                ct
            );
            // A statement waits a few seconds at most instead of hanging. Constraints between rows are checked at
            // commit, so rows that refer to each other can be written in any order.
            await db.Database.ExecuteSqlRawAsync(
                "SET LOCAL lock_timeout='3s'; SET LOCAL statement_timeout='5s'; SET CONSTRAINTS ALL DEFERRED",
                ct
            );
            if (write)
            {
                // The lock serializes the requests of one person in one school, also when there is no row to lock
                // yet. No call to the model or to another service is made while it is held.
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock({LockKey(schoolId, userId)})",
                    ct
                );
            }

            db.ChangeTracker.QueryTrackingBehavior = write
                ? QueryTrackingBehavior.TrackAll
                : QueryTrackingBehavior.NoTracking;
            return new UnitOfWorkTransaction(db, transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    /// <summary>An advisory lock is named by a 64-bit number: the first eight bytes of the hash of both identifiers.</summary>
    private static long LockKey(Guid schoolId, Guid userId)
    {
        var hash = SHA256.HashData([.. schoolId.ToByteArray(), .. userId.ToByteArray()]);
        return BinaryPrimitives.ReadInt64LittleEndian(hash);
    }
}
