namespace Vairas.ChatBackend.Mappings;

public static class MessageMappings
{
    public static SendMessageCommand ToCommand(this SendMessageRequest request)
    {
        return new(request.Text, request.SchoolId);
    }

    public static MessageResponse ToResponse(this MessageDto message)
    {
        return new(message.MessageId, message.SequenceNo, message.Role, message.Text, message.CreatedAt);
    }

    public static ChatReply ToResponse(this ChatReplyDto reply)
    {
        return new(reply.MessageId, reply.Text, reply.PreviewId, reply.RunId);
    }

    public static RunResponse ToResponse(this RunDto run)
    {
        return new(run.RunId, run.Status, run.ErrorCode, run.MessageId);
    }
}
