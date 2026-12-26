namespace Vairas.ChatBackend.Tests.Infrastructure;

/// <summary>
/// A PostgreSQL container with the chat database as the service gets it: migrated by the owner role, with the
/// grants of the runtime and operator roles and one enabled model deployment.
/// </summary>
public sealed class ChatPostgres
{
    private const string Tables = "action_confirmation, tool_invocation, assistant_run, chat_message, conversation";

    private readonly string secret = Convert.ToHexString(
        System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)
    );
    private PostgreSqlContainer container = null!;
    public string Owner { get; private set; } = "";
    public string Runtime { get; private set; } = "";
    public string Operator { get; private set; } = "";
    public Guid Deployment { get; } = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        container = new PostgreSqlBuilder("postgres:17").WithPassword(secret).Build();
        await container.StartAsync();
        var admin = container.GetConnectionString();
        await Sql(
            admin,
            $"CREATE ROLE vairas_chat_migration LOGIN PASSWORD '{secret}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS; CREATE ROLE vairas_chat_runtime LOGIN PASSWORD '{secret}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS; CREATE ROLE vairas_chat_operator LOGIN PASSWORD '{secret}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;"
        );
        await Sql(admin, "CREATE DATABASE vairas_chat_test OWNER vairas_chat_migration");
        string Connection(string role)
        {
            return new NpgsqlConnectionStringBuilder(admin)
            {
                Database = "vairas_chat_test",
                Username = role,
                Password = secret,
            }.ConnectionString;
        }

        Owner = Connection("vairas_chat_migration");
        Runtime = Connection("vairas_chat_runtime");
        Operator = Connection("vairas_chat_operator");
        await using (var db = Context(Owner))
        {
            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
        }
        await Sql(Owner, await File.ReadAllTextAsync(Path.Combine(Root, "database/runtime-grants.sql")));
        await using (var db = Context(Owner))
        {
            db.Add(
                new ModelDeployment
                {
                    Id = Deployment,
                    Provider = "Fixture",
                    ModelName = "Synthetic",
                    DeploymentName = "Synthetic",
                    Region = "local",
                    EndpointConfigKey = "Model:Endpoint",
                    CredentialSecretRef = "Model:Credential",
                    ConfigurationVersion = 1,
                    Enabled = true,
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            await db.SaveChangesAsync();
        }
    }

    /// <summary>The root of the repository.</summary>
    public static string Root
    {
        get { return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../..")); }
    }

    public static ChatDbContext Context(string connection)
    {
        return new(new DbContextOptionsBuilder<ChatDbContext>().UseNpgsql(connection).Options);
    }

    /// <summary>Empties every table a conversation writes to; the model deployment stays.</summary>
    public Task ClearAsync()
    {
        return Sql(Owner, $"TRUNCATE {Tables}");
    }

    /// <summary>The business layer on the real database, with the runtime role, and the doubles of a world around it.</summary>
    public ChatServices Service(TestWorld w, LessonDispatcherFixture? dispatcher = null)
    {
        return ChatServices.Create(services =>
        {
            AddPersistence(services);
            w.Register(services, dispatcher);
        });
    }

    /// <summary>The repositories and the unit of work on the real database, for a test that reads rows directly.</summary>
    public ServiceProvider Persistence()
    {
        var services = new ServiceCollection();
        AddPersistence(services);
        return services.BuildServiceProvider();
    }

    private void AddPersistence(IServiceCollection services)
    {
        services.AddSingleton(new PersistenceOptions { DeploymentId = Deployment });
        services.AddPersistence(_ => Runtime);
    }

    public static async Task Sql(string connection, string sql)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<T> Scalar<T>(string connection, string sql)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        return (T)(await command.ExecuteScalarAsync())!;
    }

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        if (container is not null)
        {
            await container.DisposeAsync();
        }
    }
}
