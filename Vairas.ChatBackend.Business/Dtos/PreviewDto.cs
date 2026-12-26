namespace Vairas.ChatBackend.Business.Dtos;

/// <summary>Exact saved advisory preview; not an execution permit.</summary>
public sealed record PreviewDto(
    Guid PreviewId,
    Guid OperationId,
    string Kind,
    JsonElement Arguments,
    JsonElement Display,
    JsonElement SourceRevisions,
    string ArgumentsFingerprint,
    DateTimeOffset ExpiresAt,
    string Status,
    bool ExecutionAllowed = false
);
