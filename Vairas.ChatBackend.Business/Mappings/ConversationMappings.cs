namespace Vairas.ChatBackend.Business.Mappings;

public static class ConversationMappings
{
    public static SessionDto ToDto(this Conversation conversation)
    {
        return new(
            conversation.Id,
            conversation.SchoolId,
            conversation.Status.ToString(),
            conversation.Revision,
            conversation.CreatedAt,
            conversation.ExecutionProfile
        );
    }
}
