namespace Vairas.ChatBackend.Domain.Exceptions;

/// <summary>The operation conflicts with the current state: a stale revision, a repeated key, a competing change.</summary>
public sealed class ConflictException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
