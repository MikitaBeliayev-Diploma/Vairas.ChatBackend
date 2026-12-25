namespace Vairas.ChatBackend.Mappings;

public static class SessionMappings
{
    public static CreateSessionCommand ToCommand(this CreateSessionRequest request)
    {
        return new(request.SchoolId, request.ExecutionProfile);
    }

    public static ArchiveSessionCommand ToCommand(this ArchiveRequest request)
    {
        return new(request.ExpectedRevision);
    }

    public static SessionResponse ToResponse(this SessionDto session)
    {
        return new(
            session.SessionId,
            session.SchoolId,
            session.Status,
            session.Revision,
            session.CreatedAt,
            session.ExecutionProfile
        );
    }
}
