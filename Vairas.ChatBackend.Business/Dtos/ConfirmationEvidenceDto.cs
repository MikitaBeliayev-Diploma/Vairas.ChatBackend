namespace Vairas.ChatBackend.Business.Dtos;

/// <summary>Consent evidence does not grant business dispatch.</summary>
public sealed record ConfirmationEvidenceDto(
    bool Confirmed,
    bool ExecutionAllowed = false,
    DateTimeOffset? ConfirmedAt = null,
    DateTimeOffset? ExpiresAt = null
);
