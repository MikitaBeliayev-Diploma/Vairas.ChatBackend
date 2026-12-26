namespace Vairas.ChatBackend.Tests.Infrastructure;

/// <summary>
/// The real host on the shared PostgreSQL database. The services that own school data and the language model are
/// the doubles of <see cref="World"/>; tokens are signed with a key made for this host.
/// </summary>
public sealed class ChatFactory(ChatPostgres database) : WebApplicationFactory<Program>
{
    private const string Issuer = "https://localhost:7100";
    private const string KeyId = "fixture";

    private readonly RSA rsa = RSA.Create(2048);

    public TestWorld World { get; } = new();

    public HttpClient Client()
    {
        return CreateClient(new() { BaseAddress = new("https://localhost:7800"), AllowAutoRedirect = false });
    }

    public string Token(
        string audience = "vairas-chat",
        string? subject = null,
        string? session = null,
        string? scope = null
    )
    {
        var claims = new List<Claim>
        {
            new("sub", subject ?? World.Actor.IdentityId.ToString()),
            new("sid", session ?? World.Actor.SessionId.ToString()),
        };
        if (scope is not null)
        {
            claims.Add(new("scope", scope));
        }

        return new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(
                Issuer,
                audience,
                claims,
                expires: DateTime.UtcNow.AddMinutes(10),
                signingCredentials: new(new RsaSecurityKey(rsa) { KeyId = KeyId }, SecurityAlgorithms.RsaSha256)
            )
        );
    }

    /// <summary>The rows of one table as they are stored, read with the role that owns the schema.</summary>
    public async Task<List<TEntity>> RowsAsync<TEntity>()
        where TEntity : class
    {
        await using var db = ChatPostgres.Context(database.Owner);
        return await db.Set<TEntity>().AsNoTracking().ToListAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing").UseContentRoot(Path.Combine(ChatPostgres.Root, "Vairas.ChatBackend"));
        builder.ConfigureAppConfiguration(
            (_, configuration) =>
                configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Chat"] = database.Runtime,
                        ["Store:DeploymentId"] = database.Deployment.ToString(),
                        ["AllowedHosts"] = "localhost",
                        ["Authentication:WorkloadClients:mcp-fixture:0"] = "confirmations.validate",
                    }
                )
        );
        builder.ConfigureServices(services =>
        {
            services.AddSingleton(World.Owners.Object);
            services.AddSingleton(World.Model.Object);
            services.AddSingleton<TimeProvider>(World.Clock);
            var key = new RsaSecurityKey(rsa) { KeyId = KeyId };
            foreach (var scheme in new[] { "User", "Workload" })
            {
                services.Configure<JwtBearerOptions>(scheme, options =>
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                        new() { Issuer = Issuer, SigningKeys = { key } }
                    )
                );
            }
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            rsa.Dispose();
        }
    }
}
