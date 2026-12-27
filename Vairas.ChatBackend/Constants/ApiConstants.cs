namespace Vairas.ChatBackend.Constants;

/// <summary>Names that are part of the HTTP contract: headers, problem fields, OpenAPI tags and defaults of the query string.</summary>
public static class ApiConstants
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string CorrelationIdHeader = "X-Correlation-ID";

    public const string ProblemContentType = "application/problem+json";
    public const string ProblemType = "about:blank";
    public const string ProblemCodeField = "code";
    public const string ProblemCorrelationIdField = "correlationId";
    public const string ProblemReasonField = "reason";
    public const string ProblemTraceIdField = "traceId";

    /// <summary>The title of a problem that has no reason of its own to name.</summary>
    public const string RequestNotCompletedTitle = "The chat request could not be completed.";

    public const string HealthPathPrefix = "/health";

    public const string ChatTag = "chat";
    public const string InternalTag = "chat-internal";

    /// <summary>
    /// The tag the lesson authorization check has in the published contract. It was published without a tag of its
    /// own and got the name of the service; it stays so the contract does not change.
    /// </summary>
    public const string ServiceTag = "Vairas.ChatBackend";

    /// <summary>How many items a list returns when the caller names no limit.</summary>
    public const int DefaultPageSize = 50;
}
