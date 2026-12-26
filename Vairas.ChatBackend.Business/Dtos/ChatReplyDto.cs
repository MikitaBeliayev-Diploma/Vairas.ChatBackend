namespace Vairas.ChatBackend.Business.Dtos;

/// <summary>Bounded final response to an idempotent user message.</summary>
public sealed record ChatReplyDto(Guid MessageId, string Text, Guid? PreviewId, Guid RunId);
