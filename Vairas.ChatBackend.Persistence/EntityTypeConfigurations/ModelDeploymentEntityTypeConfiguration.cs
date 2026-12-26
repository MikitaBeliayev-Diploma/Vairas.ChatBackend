namespace Vairas.ChatBackend.Persistence.EntityTypeConfigurations;

public sealed class ModelDeploymentEntityTypeConfiguration : IEntityTypeConfiguration<ModelDeployment>
{
    public void Configure(EntityTypeBuilder<ModelDeployment> builder)
    {
        builder.ToTable("ai_model_deployment");
        builder.HasKey(deployment => deployment.Id);
        builder.Property(deployment => deployment.Id).ValueGeneratedNever();
    }
}
