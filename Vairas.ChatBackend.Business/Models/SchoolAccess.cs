namespace Vairas.ChatBackend.Business.Models;

public sealed record SchoolAccess(
    Guid SchoolId,
    Guid ActorUserId,
    bool Allowed,
    bool CanAudit,
    string AccessStamp,
    DateTimeOffset ValidUntil
);
