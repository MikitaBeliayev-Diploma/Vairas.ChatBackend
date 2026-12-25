namespace Vairas.ChatBackend.Business.Models;

/// <summary>
/// What was just checked about the caller: the session is valid and this is the access to the school. Both are
/// valid for a short time only and are checked again before every step that discloses or changes something.
/// </summary>
public sealed record Admission(ChatActor Actor, SchoolAccess Access);
