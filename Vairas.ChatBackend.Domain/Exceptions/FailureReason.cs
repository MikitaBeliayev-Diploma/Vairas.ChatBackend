namespace Vairas.ChatBackend.Domain.Exceptions;

/// <summary>
/// Why an operation was refused: a stable code that is stored and audited, and the sentence a person reads. The
/// vocabulary is <see cref="FailureReasons"/>.
/// </summary>
public sealed record FailureReason(string Code, string Message);
