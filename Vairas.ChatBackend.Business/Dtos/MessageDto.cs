namespace Vairas.ChatBackend.Business.Dtos;

/// <summary>One visible history item without hidden model reasoning.</summary>
public sealed record MessageDto(Guid MessageId, long SequenceNo, string Role, string Text, DateTimeOffset CreatedAt);
