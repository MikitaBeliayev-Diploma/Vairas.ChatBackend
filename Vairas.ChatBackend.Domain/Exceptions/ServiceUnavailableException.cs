namespace Vairas.ChatBackend.Domain.Exceptions;

/// <summary>Something the assistant depends on did not do its part; nothing was changed.</summary>
public sealed class ServiceUnavailableException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
