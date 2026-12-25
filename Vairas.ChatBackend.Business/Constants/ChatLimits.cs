namespace Vairas.ChatBackend.Business.Constants;

public static class ChatLimits
{
    /// <summary>The longest message a person can send, in UTF-8 bytes.</summary>
    public const int MessageBytes = 16384;

    /// <summary>The longest answer of the model and the largest result of a tool, in UTF-8 bytes.</summary>
    public const int AnswerBytes = 32768;

    /// <summary>How many earlier messages of the person the model is reminded of.</summary>
    public const int HistoryMessages = 10;

    /// <summary>The largest total size of those earlier messages, in UTF-8 bytes.</summary>
    public const int HistoryBytes = 16384;

    public const int MaxPageSize = 100;
    public const int FingerprintLength = 64;
    public const int ToolNameLength = 64;

    /// <summary>How long the owner may take to carry out a confirmed action.</summary>
    public static readonly TimeSpan Execution = TimeSpan.FromSeconds(20);

    /// <summary>How long the bookkeeping after a failure or an execution may take, whatever happened to the request.</summary>
    public static readonly TimeSpan Cleanup = TimeSpan.FromSeconds(5);

    /// <summary>How long an action must have been under way before the recovery worker asks the owner about it.</summary>
    public static readonly TimeSpan RecoveryDelay = TimeSpan.FromSeconds(30);

    public const int RecoveryBatch = 50;
}
