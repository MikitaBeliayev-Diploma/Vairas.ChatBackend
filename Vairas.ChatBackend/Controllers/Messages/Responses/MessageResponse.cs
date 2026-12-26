namespace Vairas.ChatBackend.Controllers.Messages.Responses;

/// <summary>One visible history item without hidden model reasoning.</summary>
public sealed record MessageResponse(
    Guid MessageId,
    long SequenceNo,
    string Role,
    string Text,
    DateTimeOffset CreatedAt
);
