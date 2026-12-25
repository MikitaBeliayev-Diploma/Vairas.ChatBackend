namespace Vairas.ChatBackend.Business.Interfaces;

public interface IModelDeploymentRepository
{
    /// <summary>The model deployment the service is configured for, when it is enabled.</summary>
    Task<ModelDeployment?> FindEnabledAsync(CancellationToken ct);
}
