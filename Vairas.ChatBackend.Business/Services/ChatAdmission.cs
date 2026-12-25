namespace Vairas.ChatBackend.Business.Services;

public sealed class ChatAdmission(IChatOwners owners, TimeProvider clock) : IChatAdmission
{
    public async Task<Admission> AdmitAsync(Guid schoolId, ChatActor actor, CancellationToken ct)
    {
        InputRules.RequireId(schoolId);
        actor = await owners.ReadmitAsync(actor, ct);
        var access = await owners.AccessAsync(schoolId, actor, ct);
        // The answer must be about this school and this person, and must carry the stamp a conversation is bound to.
        if (
            access.SchoolId != schoolId
            || access.ActorUserId != actor.UserId
            || string.IsNullOrWhiteSpace(access.AccessStamp)
        )
        {
            throw new ServiceUnavailableException(FailureReasons.InvalidAuthority);
        }

        EnsureFresh(actor, access);
        return new(actor, access);
    }

    public void EnsureFresh(ChatActor actor, SchoolAccess access)
    {
        RequireFresh(actor.ValidUntil, StoredTime.Now(clock));
        RequireFresh(access.ValidUntil, StoredTime.Now(clock));
    }

    public static void RequireFresh(DateTimeOffset validUntil, DateTimeOffset now)
    {
        if (validUntil <= now)
        {
            throw new ServiceUnavailableException(FailureReasons.AdmissionExpired);
        }
    }
}
