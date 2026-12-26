namespace Vairas.ChatBackend.Constants;

/// <summary>Authentication scheme names, audiences and the token claims the service reads.</summary>
public static class SecurityConstants
{
    public const string UserScheme = "User";
    public const string WorkloadScheme = "Workload";
    public const string BearerScheme = "Bearer";
    public const string BearerPrefix = "Bearer ";

    public const string UserAudience = "vairas-chat";
    public const string WorkloadAudience = "vairas-chat-internal";

    public const string SubjectClaim = "sub";
    public const string SessionClaim = "sid";
    public const string ScopeClaim = "scope";

    /// <summary>The client ID of the scheduling service, the only caller of the lesson authorization check.</summary>
    public const string SchedulingClient = "scheduling";

    /// <summary>The scope of a workload that may ask whether a preview was confirmed.</summary>
    public const string ConfirmationValidateScope = "confirmations.validate";

    public const string HttpsScheme = "https";
}
