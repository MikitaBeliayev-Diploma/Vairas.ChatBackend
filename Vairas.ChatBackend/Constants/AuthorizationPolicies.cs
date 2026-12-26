namespace Vairas.ChatBackend.Constants;

public static class AuthorizationPolicies
{
    /// <summary>A person signed in to Vairas.</summary>
    public const string User = "user";

    /// <summary>The scheduling service asking whether one exact lesson action was confirmed.</summary>
    public const string LessonAuthorize = "lesson.authorize";

    /// <summary>An allowed workload asking whether one exact preview was confirmed.</summary>
    public const string ConfirmationRead = "confirmation.read";

    /// <summary>The rate limit of messages sent by one person.</summary>
    public const string MessageRateLimit = "messages";
}
