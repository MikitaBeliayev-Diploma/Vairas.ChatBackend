namespace Vairas.ChatBackend.Domain.Exceptions;

/// <summary>The request is well formed but a rule of the owning service refuses it.</summary>
public sealed class UnprocessableEntityException(FailureReason reason, Exception? innerException = null)
    : VairasBaseException(reason, innerException);
