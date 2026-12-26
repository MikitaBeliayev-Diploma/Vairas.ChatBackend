namespace Vairas.ChatBackend.Controllers.Sessions.Requests;

/// <summary>Compare-and-swap metadata lifecycle command.</summary>
public sealed record ArchiveRequest(long ExpectedRevision);
