namespace Vairas.ChatBackend.Business.Models;

/// <summary>Where a tool call belongs: the school, the conversation and the run that is being answered.</summary>
public sealed record RunScope(Guid SchoolId, Guid ConversationId, Guid RunId);
