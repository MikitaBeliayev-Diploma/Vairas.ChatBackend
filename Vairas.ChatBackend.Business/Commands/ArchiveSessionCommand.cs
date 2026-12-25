namespace Vairas.ChatBackend.Business.Commands;

/// <summary>Compare-and-swap metadata lifecycle command.</summary>
public sealed record ArchiveSessionCommand(long ExpectedRevision);
