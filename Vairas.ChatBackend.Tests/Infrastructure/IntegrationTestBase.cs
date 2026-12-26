namespace Vairas.ChatBackend.Tests.Infrastructure;

/// <summary>An integration test works on the shared PostgreSQL database and starts from empty tables.</summary>
public abstract class IntegrationTestBase
{
    protected ChatPostgres Database { get; private set; } = null!;

    [SetUp]
    public async Task StartWithEmptyTables()
    {
        Database = await SharedTestEnvironment.GetAsync();
        await Database.ClearAsync();
    }
}
