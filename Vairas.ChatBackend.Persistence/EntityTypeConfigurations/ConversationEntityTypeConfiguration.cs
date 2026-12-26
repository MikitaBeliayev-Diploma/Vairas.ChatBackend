namespace Vairas.ChatBackend.Persistence.EntityTypeConfigurations;

public sealed class ConversationEntityTypeConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("conversation");
        builder.HasKey(conversation => new { conversation.SchoolId, conversation.Id });
        builder.Property(conversation => conversation.Id).ValueGeneratedNever();
        // Stored as text holding the C# name of the value.
        builder.Property(conversation => conversation.Status).HasConversion<string>();
        // An idempotency key belongs to one request of a person, whichever school it was sent for.
        builder.HasIndex(conversation => new { conversation.OwnerUserId, conversation.CreationRequestId }).IsUnique();
        builder.HasIndex(conversation => new { conversation.OwnerUserId, conversation.ArchiveRequestId }).IsUnique();
    }
}
