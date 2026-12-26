namespace Vairas.ChatBackend.Persistence.EntityTypeConfigurations;

public sealed class ChatMessageEntityTypeConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("chat_message");
        builder.HasKey(message => new
        {
            message.SchoolId,
            message.ConversationId,
            message.Id,
        });
        builder.Property(message => message.Id).ValueGeneratedNever();
        // Stored as text holding the C# name of the value.
        builder.Property(message => message.Role).HasConversion<string>();
        builder
            .HasIndex(message => new
            {
                message.SchoolId,
                message.ConversationId,
                message.ClientRequestId,
            })
            .IsUnique();
        builder
            .HasIndex(message => new
            {
                message.SchoolId,
                message.ConversationId,
                message.SequenceNo,
            })
            .IsUnique();
        builder
            .HasOne<Conversation>()
            .WithMany()
            .HasForeignKey(message => new { message.SchoolId, message.ConversationId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
