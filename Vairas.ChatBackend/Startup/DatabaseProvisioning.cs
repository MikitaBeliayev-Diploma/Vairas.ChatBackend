namespace Vairas.ChatBackend.Startup;

/// <summary>Explicit, offline provisioning entry point. Never invoked by the HTTP host.</summary>
public static class DatabaseProvisioning
{
    private const string RegisterModelArgument = "--register-model";
    private const int MaxDeploymentNameLength = 160;
    private const int MaxRegionLength = 80;
    private const int MaxModelNameLength = 160;

    /// <summary>The migration role owns the database and is neither a superuser nor exempt from row-level security.</summary>
    private const string IsDedicatedOwnerSql =
        "SELECT current_user=pg_get_userbyid(datdba) AND NOT rolsuper AND NOT rolbypassrls FROM pg_database,pg_roles WHERE datname=current_database() AND rolname=current_user";

    public static async Task InitializeAsync(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable(ConfigurationConstants.MigrationConnectionVariable);
        if (string.IsNullOrWhiteSpace(connection))
        {
            throw new InvalidOperationException(
                $"Set {ConfigurationConstants.MigrationConnectionVariable} to the dedicated migration owner."
            );
        }

        await MigrateAsync();

        // A new context: the migrations may have created the enum types, and the first one read the types before.
        await using var db = new ChatDesignFactory().CreateDbContext([]);
        await db.Database.OpenConnectionAsync();
        await ((NpgsqlConnection)db.Database.GetDbConnection()).ReloadTypesAsync();
        await GrantRuntimeAsync(db);
        if (args.Contains(RegisterModelArgument, StringComparer.Ordinal))
        {
            await RegisterModelAsync(db);
        }

        Console.WriteLine(
            "Chat schema and restricted grants initialized. Registered deployments start disabled; no model was called."
        );
    }

    private static async Task MigrateAsync()
    {
        await using var db = new ChatDesignFactory().CreateDbContext([]);
        await db.Database.OpenConnectionAsync();
        await using (var command = db.Database.GetDbConnection().CreateCommand())
        {
            command.CommandText = IsDedicatedOwnerSql;
            if (await command.ExecuteScalarAsync() is not true)
            {
                throw new InvalidOperationException(
                    "Use a dedicated non-superuser database owner, never the runtime role."
                );
            }
        }

        await db.Database.MigrateAsync();
        await db.Database.CloseConnectionAsync();
    }

    private static async Task GrantRuntimeAsync(ChatDbContext db)
    {
        var grants = Path.Combine(AppContext.BaseDirectory, "database", "runtime-grants.sql");
        await db.Database.ExecuteSqlRawAsync(await File.ReadAllTextAsync(grants));
    }

    /// <summary>
    /// Stores the model deployment the configuration names, switched off. What identifies a deployment never
    /// changes: a different model, version, name or region has to be registered under a new ID.
    /// </summary>
    private static async Task RegisterModelAsync(ChatDbContext db)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var id = Guid.Parse(
            configuration[ConfigurationConstants.DeploymentIdKey]
                ?? throw new InvalidOperationException("Set Store__DeploymentId.")
        );
        if (id == Guid.Empty)
        {
            throw new InvalidOperationException("DeploymentId must be nonempty.");
        }

        var deployment = Required(configuration, ConfigurationConstants.ModelDeploymentKey, MaxDeploymentNameLength);
        var region = Required(configuration, ConfigurationConstants.ModelRegionKey, MaxRegionLength);
        var model = Required(configuration, ConfigurationConstants.ModelNameKey, MaxModelNameLength);
        var version = configuration[ConfigurationConstants.ModelVersionKey];
        var existing = await db.ModelDeployments.SingleOrDefaultAsync(m => m.Id == id);
        if (existing is null)
        {
            db.Add(
                new ModelDeployment
                {
                    Id = id,
                    Provider = IntegrationConstants.ModelProvider,
                    ModelName = model,
                    ModelVersion = version,
                    DeploymentName = deployment,
                    Region = region,
                    EndpointConfigKey = ConfigurationConstants.ModelEndpointKey,
                    CredentialSecretRef = ConfigurationConstants.ModelCredentialKey,
                    ConfigurationVersion = 1,
                    Enabled = false,
                    CreatedAt = DateTimeOffset.UtcNow,
                }
            );
            await db.SaveChangesAsync();
            return;
        }

        if (
            existing.Provider != IntegrationConstants.ModelProvider
            || existing.ModelName != model
            || existing.ModelVersion != version
            || existing.DeploymentName != deployment
            || existing.Region != region
        )
        {
            throw new InvalidOperationException(
                "Deployment identity is immutable; register a new DeploymentId for changed configuration."
            );
        }
    }

    private static string Required(IConfiguration configuration, string key, int maxLength)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            throw new InvalidOperationException($"Configure {key}.");
        }

        return value;
    }
}
