namespace Vairas.ChatBackend.Controllers.Messages.Requests;

/// <summary>User text only; an optional school must match the session.</summary>
public sealed record SendMessageRequest(string Text, Guid? SchoolId = null);
