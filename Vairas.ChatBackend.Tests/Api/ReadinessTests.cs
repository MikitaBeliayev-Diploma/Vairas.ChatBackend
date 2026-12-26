namespace Vairas.ChatBackend.Tests.Api;

/// <summary>The readiness check of the real host on a real database, with the role the service runs as.</summary>
[Category("Integration")]
public sealed class ReadinessTests : IntegrationTestBase
{
    private static readonly Uri Ready = new("https://localhost:7800/health/ready");

    private static readonly Uri Live = new("https://localhost:7800/health/live");

    [Test]
    public async Task Ready_when_the_runtime_role_can_read_every_table()
    {
        await using var host = Host(Database.Runtime);
        using var client = host.CreateClient();

        using var response = await client.GetAsync(Ready);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Not_ready_when_a_table_cannot_be_read()
    {
        // The operator role may read the model deployments and nothing else.
        await using var host = Host(Database.Operator);
        using var client = host.CreateClient();

        using var ready = await client.GetAsync(Ready);
        using var live = await client.GetAsync(Live);

        Assert.That(ready.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        // The process itself is running: only readiness depends on the database.
        Assert.That(live.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private static WebApplicationFactory<Program> Host(string connection)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder
                .UseEnvironment("Testing")
                .UseContentRoot(Path.Combine(ChatPostgres.Root, "Vairas.ChatBackend"))
                .ConfigureAppConfiguration(
                    (_, configuration) =>
                        configuration.AddInMemoryCollection(
                            new Dictionary<string, string?>
                            {
                                ["ConnectionStrings:Chat"] = connection,
                                ["AllowedHosts"] = "localhost",
                            }
                        )
                )
        );
    }
}
