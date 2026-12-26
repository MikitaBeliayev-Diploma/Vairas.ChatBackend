namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>
/// The transaction of one person in one school. Row-level security shows only the conversations of that person in
/// that school and what belongs to them, so every read and write of the repositories happens inside one.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Begins a transaction. A writing one waits for the other writing transactions of the same person in the same
    /// school, so two requests of one person never interleave; a reading one does not track what it reads.
    /// </summary>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(Guid schoolId, Guid userId, bool write, CancellationToken ct);
}
