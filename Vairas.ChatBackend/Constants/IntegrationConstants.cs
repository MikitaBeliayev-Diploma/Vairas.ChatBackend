namespace Vairas.ChatBackend.Constants;

/// <summary>
/// Outgoing calls: the HTTP clients, the routes that are called and the fixed values sent or expected in those
/// calls.
/// </summary>
public static class IntegrationConstants
{
    /// <summary>
    /// The client of the services that own the data: Authentication, School Management and the gateway. The name
    /// does not change: tests put their own handler under it.
    /// </summary>
    public const string OwnersClientName = "owners";

    /// <summary>The client of the tool server. The name does not change for the same reason.</summary>
    public const string McpClientName = "mcp";

    public static readonly TimeSpan OwnerTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan McpTimeout = TimeSpan.FromSeconds(20);

    /// <summary>One tool call with everything it needs: the token, the catalogue and the call itself.</summary>
    public static readonly TimeSpan McpCallDeadline = TimeSpan.FromSeconds(20);

    /// <summary>The largest reply read from an owner or from the tool server.</summary>
    public const int MaxResponseBytes = 512 * 1024;

    /// <summary>The largest structured result of one tool call.</summary>
    public const int MaxToolResultSize = 32 * 1024;

    public const int MaxJsonDepth = 32;

    /// <summary>For how long, in seconds, a checked session is trusted; never longer than the session itself.</summary>
    public const int ActorTrustSeconds = 30;

    // Authentication
    public const string TokenPath = "connect/token";
    public const string SessionValidationPath = "internal/v1/sessions/validate";

    // Gateway
    public const string SelfProfilePath = "api/v1/users/me";
    public const string ActiveUserStatus = "Active";

    // School Management
    public const string AssistantAccessPath = "internal/v1/assistant/access";

    // Tool server: what a tool says about itself in the catalogue
    public const string ToolContractVersionMeta = "toolContractVersion";
    public const string ExecutionProfileMeta = "executionProfile";

    // Model
    public const string ModelProvider = "AzureOpenAI";
}
