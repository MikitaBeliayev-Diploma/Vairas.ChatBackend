namespace Vairas.ChatBackend.Persistence.Repositories;

/// <summary>The row of the database function <c>chat_confirmation</c>.</summary>
internal sealed class ConfirmationRow
{
    public DateTimeOffset ConfirmedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}
