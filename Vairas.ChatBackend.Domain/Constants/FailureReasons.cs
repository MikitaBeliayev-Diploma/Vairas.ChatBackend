namespace Vairas.ChatBackend.Domain.Constants;

/// <summary>
/// Every reason the assistant refuses or fails for. The code is stored with the run or the tool call, shown in the
/// audit of the school and handed to the model, so it never changes; the sentence is what a person reads.
/// </summary>
public static class FailureReasons
{
    // The request itself is wrong.
    public static readonly FailureReason ValidationFailed = new("VALIDATION_FAILED", "The request is not valid.");
    public static readonly FailureReason DuplicateProperty = new(
        "DUPLICATE_PROPERTY",
        "A JSON object names the same property twice."
    );
    public static readonly FailureReason UnsafeNumber = new(
        "UNSAFE_NUMBER",
        "A number is not a whole number that every client reads the same way."
    );
    public static readonly FailureReason InvalidUnicode = new(
        "INVALID_UNICODE",
        "The text contains a broken Unicode character."
    );
    public static readonly FailureReason MessageSizeInvalid = new(
        "MESSAGE_SIZE_INVALID",
        "The message is empty or longer than 16 KB."
    );
    public static readonly FailureReason ExactApprovalRequired = new(
        "EXACT_APPROVAL_REQUIRED",
        "The approval must name the operation it approves and say that it approves it."
    );
    public static readonly FailureReason ExecutionProfileInvalid = new(
        "EXECUTION_PROFILE_INVALID",
        "The execution profile is not one the assistant supports."
    );
    public static readonly FailureReason InvalidToolArguments = new(
        "INVALID_TOOL_ARGUMENTS",
        "The arguments of the tool call are not valid."
    );
    public static readonly FailureReason MissingToolArgument = new(
        "MISSING_TOOL_ARGUMENT",
        "A required argument of the tool call is missing."
    );
    public static readonly FailureReason PreviewLimitExceeded = new(
        "PREVIEW_LIMIT_EXCEEDED",
        "One answer can prepare only one action."
    );
    public static readonly FailureReason QueryWindowExceeded = new(
        "QUERY_WINDOW_EXCEEDED",
        "The period asked for is empty or longer than 31 days."
    );
    public static readonly FailureReason SchoolTimeAmbiguous = new(
        "SCHOOL_TIME_AMBIGUOUS",
        "That clock time happens twice on the day the clocks go back; name the UTC offset."
    );
    public static readonly FailureReason SchoolTimeDoesNotExist = new(
        "SCHOOL_TIME_DOES_NOT_EXIST",
        "That clock time is skipped on the day the clocks go forward."
    );
    public static readonly FailureReason ToolLimitExceeded = new(
        "TOOL_LIMIT_EXCEEDED",
        "The assistant needed more tool calls than one answer allows."
    );
    public static readonly FailureReason ToolNotAllowed = new("TOOL_NOT_ALLOWED", "The assistant has no such tool.");

    // The caller is not who the operation needs.
    public static readonly FailureReason AuthenticationRequired = new(
        "AUTHENTICATION_REQUIRED",
        "Authentication is required."
    );
    public static readonly FailureReason SessionInvalid = new("SESSION_INVALID", "The session is no longer valid.");
    public static readonly FailureReason ProfileInactive = new("PROFILE_INACTIVE", "The user profile is not active.");
    public static readonly FailureReason ResourceNotAvailable = new(
        "RESOURCE_NOT_AVAILABLE",
        "The resource does not exist or is not available to you."
    );

    // The operation conflicts with the current state.
    public static readonly FailureReason RevisionConflict = new(
        "REVISION_CONFLICT",
        "The conversation was changed in the meantime."
    );
    public static readonly FailureReason IdempotencyKeyReused = new(
        "IDEMPOTENCY_KEY_REUSED",
        "The idempotency key was already used for a different request."
    );
    public static readonly FailureReason ConversationArchived = new(
        "CONVERSATION_ARCHIVED",
        "The conversation is archived."
    );
    public static readonly FailureReason RunInProgress = new(
        "RUN_IN_PROGRESS",
        "The previous message is still being answered."
    );
    public static readonly FailureReason RunClosed = new("RUN_CLOSED", "The answer was closed before it finished.");
    public static readonly FailureReason RunFailed = new("RUN_FAILED", "The answer to that message failed.");
    public static readonly FailureReason ConfirmationMismatch = new(
        "CONFIRMATION_MISMATCH",
        "The approval does not match the action that was shown."
    );
    public static readonly FailureReason PreviewNotConfirmable = new(
        "PREVIEW_NOT_CONFIRMABLE",
        "The prepared action can no longer be confirmed."
    );
    public static readonly FailureReason PreviewNotExecutable = new(
        "PREVIEW_NOT_EXECUTABLE",
        "The prepared action expired or was cancelled and can no longer be carried out."
    );
    public static readonly FailureReason PreviewOnly = new(
        "PREVIEW_ONLY",
        "This conversation only prepares actions; it cannot carry them out."
    );
    public static readonly FailureReason PreviewStale = new(
        "PREVIEW_STALE",
        "The schedule changed since the action was prepared; ask for a new preview."
    );
    public static readonly FailureReason ExecutionInProgress = new(
        "EXECUTION_IN_PROGRESS",
        "Another action of this conversation is being carried out."
    );
    public static readonly FailureReason OwnerConflict = new(
        "OWNER_CONFLICT",
        "The service that owns the data refused the action because of its current state."
    );
    public static readonly FailureReason OwnerInputRejected = new(
        "OWNER_INPUT_REJECTED",
        "The service that owns the data did not accept the values."
    );

    // Something the assistant depends on did not do its part.
    public static readonly FailureReason DependencyUnavailable = new(
        "DEPENDENCY_UNAVAILABLE",
        "A service the assistant depends on is unavailable."
    );
    public static readonly FailureReason AdmissionExpired = new(
        "ADMISSION_EXPIRED",
        "The check of the session and of the school access is out of date."
    );
    public static readonly FailureReason IdentityBindingInvalid = new(
        "IDENTITY_BINDING_INVALID",
        "The session does not belong to this user."
    );
    public static readonly FailureReason InvalidAuthority = new(
        "INVALID_AUTHORITY",
        "The answer about the school access does not match the question."
    );
    public static readonly FailureReason WorkloadTokenRejected = new(
        "WORKLOAD_TOKEN_REJECTED",
        "The service could not obtain its own access token."
    );
    public static readonly FailureReason DelegationRejected = new(
        "DELEGATION_REJECTED",
        "The delegated token for the tool call was refused."
    );
    public static readonly FailureReason OwnerUnavailable = new(
        "OWNER_UNAVAILABLE",
        "The service that owns the data is unavailable."
    );
    public static readonly FailureReason OwnerTimeout = new(
        "OWNER_TIMEOUT",
        "The service that owns the data did not answer in time."
    );
    public static readonly FailureReason OwnerResponseInvalid = new(
        "OWNER_RESPONSE_INVALID",
        "The service that owns the data returned an answer that cannot be read."
    );
    public static readonly FailureReason OwnerResponseTooLarge = new(
        "OWNER_RESPONSE_TOO_LARGE",
        "The service that owns the data returned more data than allowed."
    );
    public static readonly FailureReason OwnerPreviewInvalid = new(
        "OWNER_PREVIEW_INVALID",
        "The service that owns the data returned a preview that does not match the request."
    );
    public static readonly FailureReason McpDisabled = new("MCP_DISABLED", "The tool server is switched off.");
    public static readonly FailureReason McpConfigurationInvalid = new(
        "MCP_CONFIGURATION_INVALID",
        "The address of the tool server is not configured correctly."
    );
    public static readonly FailureReason McpContractMismatch = new(
        "MCP_CONTRACT_MISMATCH",
        "The tool server offers tools other than the agreed ones."
    );
    public static readonly FailureReason McpUnavailable = new("MCP_UNAVAILABLE", "The tool server is unavailable.");
    public static readonly FailureReason McpTimeout = new("MCP_TIMEOUT", "The tool server did not answer in time.");
    public static readonly FailureReason McpResponseInvalid = new(
        "MCP_RESPONSE_INVALID",
        "The tool server returned a result that does not match its contract."
    );
    public static readonly FailureReason McpResponseTooLarge = new(
        "MCP_RESPONSE_TOO_LARGE",
        "The tool server returned more data than allowed."
    );
    public static readonly FailureReason McpToolRejected = new(
        "MCP_TOOL_REJECTED",
        "The tool server refused the tool call."
    );
    public static readonly FailureReason ToolResultTooLarge = new(
        "TOOL_RESULT_TOO_LARGE",
        "A tool returned more data than the assistant can read."
    );
    public static readonly FailureReason ModelDisabled = new("MODEL_DISABLED", "The assistant is switched off.");
    public static readonly FailureReason ModelNotConfigured = new(
        "MODEL_NOT_CONFIGURED",
        "No model deployment is enabled."
    );
    public static readonly FailureReason ModelConfigurationInvalid = new(
        "MODEL_CONFIGURATION_INVALID",
        "The model deployment does not match the configuration."
    );
    public static readonly FailureReason ModelResponseInvalid = new(
        "MODEL_RESPONSE_INVALID",
        "The model returned an empty or oversized answer."
    );
    public static readonly FailureReason ModelFailure = new("MODEL_FAILURE", "The model call failed.");
    public static readonly FailureReason RunTimeout = new("RUN_TIMEOUT", "The answer took longer than allowed.");
    public static readonly FailureReason RunStateInvalid = new(
        "RUN_STATE_INVALID",
        "The stored state of the answer is inconsistent."
    );
    public static readonly FailureReason RequestCancelled = new(
        "REQUEST_CANCELLED",
        "The request was cancelled before the answer was ready."
    );
    public static readonly FailureReason LessonActionsDisabled = new(
        "LESSON_ACTIONS_DISABLED",
        "Carrying out assistant actions is switched off."
    );
    public static readonly FailureReason ExecutionOutcomeUnknown = new(
        "EXECUTION_OUTCOME_UNKNOWN",
        "It is not known yet whether the action was carried out."
    );
    public static readonly FailureReason SchoolTimeZoneInvalid = new(
        "SCHOOL_TIME_ZONE_INVALID",
        "The time zone of the school is not configured correctly."
    );

    // Recorded with a run or a tool call that the service itself closed; never thrown.
    public static readonly FailureReason RunInterrupted = new(
        "RUN_INTERRUPTED",
        "The answer was interrupted and closed later."
    );
    public static readonly FailureReason AccessChanged = new(
        "ACCESS_CHANGED",
        "The access to the school changed while the conversation was open."
    );
    public static readonly FailureReason PreviewSuperseded = new(
        "PREVIEW_SUPERSEDED",
        "A newer prepared action replaced this one."
    );

    /// <summary>
    /// A refusal of the service that owns the data, under the code that service gave it. The code is kept as it
    /// came: it is what the audit shows and what the model explains.
    /// </summary>
    public static FailureReason OfOwner(string code)
    {
        return new(code, "The service that owns the data refused the action.");
    }

    /// <summary>A failure the tool server reported under a code of its own.</summary>
    public static FailureReason OfToolServer(string code)
    {
        return new(code, McpToolRejected.Message);
    }

    /// <summary>The reason an earlier answer was closed with, read back from its stored code.</summary>
    public static FailureReason OfClosedRun(string code)
    {
        return new(code, RunFailed.Message);
    }
}
