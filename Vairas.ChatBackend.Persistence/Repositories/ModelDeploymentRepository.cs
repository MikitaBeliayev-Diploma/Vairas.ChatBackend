namespace Vairas.ChatBackend.Persistence.Repositories;

public sealed class ModelDeploymentRepository(ChatDbContext db, PersistenceOptions options) : IModelDeploymentRepository
{
    public Task<ModelDeployment?> FindEnabledAsync(CancellationToken ct)
    {
        return db
            .ModelDeployments.AsNoTracking()
            .SingleOrDefaultAsync(deployment => deployment.Id == options.DeploymentId && deployment.Enabled, ct);
    }
}
