namespace Vairas.ChatBackend.Constants;

/// <summary>Names that are part of the HTTP contract: headers, OpenAPI tags and defaults of the query string.</summary>
public static class ApiConstants
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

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
