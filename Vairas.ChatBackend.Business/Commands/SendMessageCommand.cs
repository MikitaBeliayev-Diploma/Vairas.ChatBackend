namespace Vairas.ChatBackend.Business.Commands;

/// <summary>User text only; an optional school must match the session.</summary>
public sealed record SendMessageCommand(string Text, Guid? SchoolId = null);
