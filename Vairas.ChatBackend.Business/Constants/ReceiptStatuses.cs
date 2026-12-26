namespace Vairas.ChatBackend.Business.Constants;

/// <summary>How the owner answered a confirmed action.</summary>
public static class ReceiptStatuses
{
    public const string Committed = "Committed";
    public const string Rejected = "Rejected";

    /// <summary>The owner did not answer, so the action may or may not have been carried out.</summary>
    public const string Unknown = "Unknown";
}
