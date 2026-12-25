namespace Vairas.ChatBackend.Controllers.Validations.Responses;

/// <summary>Consent evidence does not grant business dispatch.</summary>
public sealed record ConfirmationEvidence(
    bool Confirmed,
    bool ExecutionAllowed = false,
    DateTimeOffset? ConfirmedAt = null,
    DateTimeOffset? ExpiresAt = null
);
