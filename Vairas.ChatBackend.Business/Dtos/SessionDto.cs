namespace Vairas.ChatBackend.Business.Dtos;

/// <summary>Private conversation metadata.</summary>
public sealed record SessionDto(
    Guid SessionId,
    Guid SchoolId,
    string Status,
    long Revision,
    DateTimeOffset CreatedAt,
    string ExecutionProfile = ExecutionProfiles.PreviewOnly
);
