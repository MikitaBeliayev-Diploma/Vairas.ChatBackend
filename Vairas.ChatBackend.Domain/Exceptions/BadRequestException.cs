namespace Vairas.ChatBackend.Domain.Exceptions;

/// <summary>The request itself is wrong: a missing or malformed value.</summary>
public sealed class BadRequestException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
