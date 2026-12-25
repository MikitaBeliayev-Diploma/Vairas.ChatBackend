namespace Vairas.ChatBackend.Persistence.DataAccess;

/// <summary>Creates the context for the EF Core tools and for the provisioning command, with the migration role.</summary>
public sealed class ChatDesignFactory : IDesignTimeDbContextFactory<ChatDbContext>
{
    private const string ConnectionVariable = "VAIRAS_CHAT_MIGRATION_CONNECTION";
    private const string DesignConnection = "Host=localhost;Database=vairas_chat_design;Username=design";

    public ChatDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable(ConnectionVariable) ?? DesignConnection;
        return new(new DbContextOptionsBuilder<ChatDbContext>().UseNpgsql(connection, ChatDbContext.Enums).Options);
    }
}
