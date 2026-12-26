namespace Vairas.ChatBackend.Constants;

/// <summary>Names of configuration sections, keys and environment variables read by the host.</summary>
public static class ConfigurationConstants
{
    public const string ConnectionStringsSection = "ConnectionStrings";
    public const string AuthenticationSection = "Authentication";
    public const string DependenciesSection = "Dependencies";
    public const string ModelSection = "Model";
    public const string ChatSection = "Chat";
    public const string PromptSection = "Prompt";
    public const string McpSection = "Mcp";

    /// <summary>The section of <c>PersistenceOptions</c>. It keeps the name it was deployed with.</summary>
    public const string PersistenceSection = "Store";

    public const string DeploymentIdKey = "Store:DeploymentId";
    public const string ModelDeploymentKey = "Model:Deployment";
    public const string ModelRegionKey = "Model:Region";
    public const string ModelNameKey = "Model:Name";
    public const string ModelVersionKey = "Model:Version";

    /// <summary>Stored with a deployment: the names of the settings that hold its endpoint and its credential.</summary>
    public const string ModelEndpointKey = "Model:Endpoint";
    public const string ModelCredentialKey = "Model:Credential";

    public const string AuthBaseUrlKey = "Dependencies:AuthBaseUrl";
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The connection of the migration role; read only by the <c>--initialize</c> command.</summary>
    public const string MigrationConnectionVariable = "VAIRAS_CHAT_MIGRATION_CONNECTION";

    /// <summary>Has to be set to <see cref="LiveProbeSyntheticOnly"/> before <c>--probe-model</c> calls the model.</summary>
    public const string LiveProbeVariable = "VAIRAS_CHAT_LIVE_PROBE";
    public const string LiveProbeSyntheticOnly = "synthetic-only";

    /// <summary>The environment of the automated tests; like Development, it serves the OpenAPI document.</summary>
    public const string TestingEnvironment = "Testing";
}
