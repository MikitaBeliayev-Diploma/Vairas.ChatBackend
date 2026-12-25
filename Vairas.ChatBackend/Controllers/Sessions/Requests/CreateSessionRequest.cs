namespace Vairas.ChatBackend.Controllers.Sessions.Requests;

/// <summary>Create a conversation under one current authorized school.</summary>
public sealed record CreateSessionRequest(Guid SchoolId, string ExecutionProfile = ExecutionProfiles.PreviewOnly);
