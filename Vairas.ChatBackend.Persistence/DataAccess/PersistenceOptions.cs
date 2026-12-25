namespace Vairas.ChatBackend.Persistence.DataAccess;

/// <summary>Bound from the "Store" section.</summary>
public sealed class PersistenceOptions
{
    /// <summary>The row of <c>ai_model_deployment</c> the service answers with.</summary>
    public Guid DeploymentId { get; set; }
}
