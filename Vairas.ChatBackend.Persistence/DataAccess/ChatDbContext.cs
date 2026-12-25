namespace Vairas.ChatBackend.Persistence.DataAccess;

public sealed partial class ChatDbContext(DbContextOptions<ChatDbContext> options) : DbContext(options)
{
    /// <summary>Timestamps are stored to the microsecond, the most PostgreSQL keeps.</summary>
    private const int TimestampPrecision = 6;

    /// <summary>
    /// One instance for every context: Entity Framework compares enum mappings by reference, and a new translator
    /// per context would make it build its internal services again for each one.
    /// </summary>
    private static readonly NpgsqlNullNameTranslator EnumLabels = new();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ChatMessage> Messages => Set<ChatMessage>();

    public DbSet<AssistantRun> Runs => Set<AssistantRun>();

    public DbSet<ToolInvocation> ToolInvocations => Set<ToolInvocation>();

    public DbSet<ActionConfirmation> ActionConfirmations => Set<ActionConfirmation>();

    public DbSet<ModelDeployment> ModelDeployments => Set<ModelDeployment>();

    /// <summary>The five PostgreSQL enum types of the schema; their labels are the names of the C# values.</summary>
    public static void Enums(NpgsqlDbContextOptionsBuilder options)
    {
        var names = EnumLabels;
        options.MapEnum<ConversationStatus>("conversation_status", nameTranslator: names);
        options.MapEnum<MessageRole>("message_role", nameTranslator: names);
        options.MapEnum<RunStatus>("run_status", nameTranslator: names);
        options.MapEnum<ToolEffect>("tool_effect", nameTranslator: names);
        options.MapEnum<InvocationStatus>("invocation_status", nameTranslator: names);
    }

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
