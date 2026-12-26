namespace Vairas.ChatBackend.Business.Commands;

/// <summary>Create a conversation under one current authorized school.</summary>
public sealed record CreateSessionCommand(Guid SchoolId, string ExecutionProfile = ExecutionProfiles.PreviewOnly);
