namespace Vairas.ChatBackend.Persistence.EntityTypeConfigurations;

public sealed class ActionConfirmationEntityTypeConfiguration : IEntityTypeConfiguration<ActionConfirmation>
{
    public void Configure(EntityTypeBuilder<ActionConfirmation> builder)
    {
        builder.ToTable("action_confirmation");
        builder.HasKey(confirmation => new
        {
            confirmation.SchoolId,
            confirmation.ConversationId,
            confirmation.InvocationId,
        });
        builder.Property(confirmation => confirmation.InvocationId).ValueGeneratedNever();
        // The database dates a confirmation with its own clock; the value sent by the service is ignored and the
        // stored one is read back.
        builder
            .Property(confirmation => confirmation.ConfirmedAt)
            .ValueGeneratedOnAdd()
            .Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        builder
            .HasOne<Conversation>()
            .WithMany()
            .HasForeignKey(confirmation => new { confirmation.SchoolId, confirmation.ConversationId })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ToolInvocation>()
            .WithMany()
            .HasForeignKey(confirmation => new
            {
                confirmation.SchoolId,
                confirmation.ConversationId,
                confirmation.InvocationId,
            })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
