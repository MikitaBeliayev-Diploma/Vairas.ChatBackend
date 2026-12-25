namespace Vairas.ChatBackend.Persistence.EntityTypeConfigurations;

public sealed class AssistantRunEntityTypeConfiguration : IEntityTypeConfiguration<AssistantRun>
{
    public void Configure(EntityTypeBuilder<AssistantRun> builder)
    {
        builder.ToTable("assistant_run");
        builder.HasKey(run => new
        {
            run.SchoolId,
            run.ConversationId,
            run.Id,
        });
        builder.Property(run => run.Id).ValueGeneratedNever();
        builder
            .HasOne<Conversation>()
            .WithMany()
            .HasForeignKey(run => new { run.SchoolId, run.ConversationId })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ModelDeployment>()
            .WithMany()
            .HasForeignKey(run => run.ModelDeploymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ChatMessage>()
            .WithMany()
            .HasForeignKey(run => new
            {
                run.SchoolId,
                run.ConversationId,
                run.TriggerMessageId,
            })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<ChatMessage>()
            .WithMany()
            .HasForeignKey(run => new
            {
                run.SchoolId,
                run.ConversationId,
                run.ResponseMessageId,
            })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
