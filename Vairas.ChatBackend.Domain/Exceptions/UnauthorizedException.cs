namespace Vairas.ChatBackend.Domain.Exceptions;

/// <summary>The caller is not signed in, or the session is no longer valid.</summary>
public sealed class UnauthorizedException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
