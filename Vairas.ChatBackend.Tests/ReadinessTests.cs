using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Vairas.ChatBackend.Tests;

/// <summary>The readiness check of the real host on a real database, with the role the service runs as.</summary>
[Trait("Category", "Postgres")]
public sealed class ReadinessTests(ChatPostgres pg) : IClassFixture<ChatPostgres>
{
    private static readonly Uri Ready = new("https://localhost:7800/health/ready");
    private static readonly Uri Live = new("https://localhost:7800/health/live");

    [Fact]
    public async Task Ready_when_the_runtime_role_can_read_every_table()
    {
        await using var host = Host(pg.Runtime);
        using var client = host.CreateClient();

        using var response = await client.GetAsync(Ready);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Not_ready_when_a_table_cannot_be_read()
    {
        // The operator role may read the model deployments and nothing else.
        await using var host = Host(pg.Operator);
        using var client = host.CreateClient();

        using var ready = await client.GetAsync(Ready);
        using var live = await client.GetAsync(Live);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        // The process itself is running: only readiness depends on the database.
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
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
