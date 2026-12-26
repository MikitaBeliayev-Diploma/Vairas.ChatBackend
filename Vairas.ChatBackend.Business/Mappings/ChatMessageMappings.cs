namespace Vairas.ChatBackend.Business.Mappings;

public static class ChatMessageMappings
{
    public static MessageDto ToDto(this ChatMessage message)
    {
        return new(message.Id, message.SequenceNo, message.Role.ToString(), message.Content, message.CreatedAt);
    }
}
