namespace Vairas.ChatBackend.Persistence.DataAccess;

public sealed partial class ChatDbContext(DbContextOptions<ChatDbContext> options) : DbContext(options)
{
    /// <summary>Timestamps are stored to the microsecond, the most PostgreSQL keeps.</summary>
    private const int TimestampPrecision = 6;

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ChatMessage> Messages => Set<ChatMessage>();

    public DbSet<AssistantRun> Runs => Set<AssistantRun>();

    public DbSet<ToolInvocation> ToolInvocations => Set<ToolInvocation>();

    public DbSet<ActionConfirmation> ActionConfirmations => Set<ActionConfirmation>();

    public DbSet<ModelDeployment> ModelDeployments => Set<ModelDeployment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChatDbContext).Assembly);
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
        {
            property.SetColumnName(SnakeCase().Replace(property.Name, "$1_$2").ToLowerInvariant());
            if ((Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(DateTimeOffset))
            {
                property.SetPrecision(TimestampPrecision);
            }
        }
    }

    /// <summary>The place in a property name where a new word starts: <c>SchoolId</c> becomes <c>school_id</c>.</summary>
    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex SnakeCase();
}
