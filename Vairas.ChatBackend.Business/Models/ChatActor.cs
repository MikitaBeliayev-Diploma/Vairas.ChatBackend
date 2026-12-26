namespace Vairas.ChatBackend.Business.Models;

public sealed record ChatActor(
    Guid IdentityId,
    Guid SessionId,
    Guid UserId,
    string UserBearer,
    DateTimeOffset ValidUntil
);
