namespace Vairas.ChatBackend.Constants;

/// <summary>
/// Machine-readable codes returned in the <c>code</c> field of a problem response. A refusal of a service gets the
/// code of its kind (see <c>ExceptionExtensions</c>) and names its reason in the title; the reason codes themselves
/// are data and live in <c>FailureReasons</c>.
/// </summary>
public static class ApiErrorCodes
{
    public const string AccessDenied = "ACCESS_DENIED";
    public const string AuthenticationRequired = "AUTHENTICATION_REQUIRED";
    public const string BusinessRuleRejected = "BUSINESS_RULE_REJECTED";
    public const string DependencyUnavailable = "DEPENDENCY_UNAVAILABLE";
    public const string HttpError = "HTTP_ERROR";
    public const string InternalError = "INTERNAL_ERROR";
    public const string NotFound = "NOT_FOUND";
    public const string RateLimited = "RATE_LIMITED";
    public const string ResourceConflict = "RESOURCE_CONFLICT";
    public const string TlsRequired = "TLS_REQUIRED";
    public const string TrustedConfirmationOriginRequired = "TRUSTED_CONFIRMATION_ORIGIN_REQUIRED";
    public const string ValidationFailed = "VALIDATION_FAILED";
}
