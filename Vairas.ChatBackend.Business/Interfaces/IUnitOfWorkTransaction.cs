namespace Vairas.ChatBackend.Business.Interfaces;

/// <summary>A started transaction. Disposing it without a commit rolls every change back.</summary>
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    /// <summary>
    /// Sends the changes made so far to the database and keeps the transaction open. The database checks every
    /// change of a state against the rows it refers to, so a row is sent before the next change that builds on it.
    /// </summary>
    Task SaveAsync(CancellationToken ct);

    /// <summary>Saves the changes of the tracked entities and commits.</summary>
    Task CommitAsync(CancellationToken ct);
}
