namespace Vairas.ChatBackend.Domain.Exceptions;

/// <summary>
/// An expected refusal. The type says what kind of answer the caller gets; the reason says why. Unlike in the other
/// services the reason is kept on the exception, because here it is data: it is stored with the run or the tool
/// call, shown in the audit of the school and explained to the person by the model.
/// </summary>
public abstract class VairasBaseException(FailureReason reason, Exception? innerException = null)
    : Exception(reason.Message, innerException)
{
    public FailureReason Reason { get; } = reason;
}
