namespace Vairas.ChatBackend.Integrations;

public interface IWorkloadTokens
{
    Task<string> GetAsync(CancellationToken ct);
}
