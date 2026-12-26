namespace Vairas.ChatBackend.Persistence.EntityTypeConfigurations;

public sealed class ToolInvocationEntityTypeConfiguration : IEntityTypeConfiguration<ToolInvocation>
{
    private const string Json = "jsonb";

    public void Configure(EntityTypeBuilder<ToolInvocation> builder)
    {
        builder.ToTable("tool_invocation");
        builder.HasKey(invocation => new
        {
            invocation.SchoolId,
            invocation.ConversationId,
            invocation.Id,
        });
        builder.Property(invocation => invocation.Id).ValueGeneratedNever();
        // Both are stored as text holding the C# name of the value.
        builder.Property(invocation => invocation.Effect).HasConversion<string>();
        builder.Property(invocation => invocation.Status).HasConversion<string>();
        builder.Property(invocation => invocation.CanonicalArguments).HasColumnType(Json);
        builder.Property(invocation => invocation.Preview).HasColumnType(Json);
        builder.Property(invocation => invocation.ExpectedSourceRevisions).HasColumnType(Json);
        builder.Property(invocation => invocation.ResultSummary).HasColumnType(Json);
        builder.HasIndex(invocation => new { invocation.SchoolId, invocation.Id }).IsUnique();
        builder.HasIndex(invocation => new { invocation.SchoolId, invocation.OperationId }).IsUnique();
        builder
            .HasOne<Conversation>()
            .WithMany()
            .HasForeignKey(invocation => new { invocation.SchoolId, invocation.ConversationId })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<AssistantRun>()
            .WithMany()
            .HasForeignKey(invocation => new
            {
                invocation.SchoolId,
                invocation.ConversationId,
                invocation.RunId,
            })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
