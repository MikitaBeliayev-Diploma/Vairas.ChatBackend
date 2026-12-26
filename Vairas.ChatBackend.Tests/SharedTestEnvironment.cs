namespace Vairas.ChatBackend.Tests;

/// <summary>
/// One PostgreSQL container for all integration tests of a run. It starts when the first integration test asks for
/// it, so a run of unit tests alone needs no Docker.
/// </summary>
[SetUpFixture]
public sealed class SharedTestEnvironment
{
    private static readonly Lazy<Task<ChatPostgres>> Database = new(StartAsync);

    public static Task<ChatPostgres> GetAsync()
    {
        return Database.Value;
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        if (Database.IsValueCreated)
        {
            await (await Database.Value).DisposeAsync();
        }
    }

    private static async Task<ChatPostgres> StartAsync()
    {
        var database = new ChatPostgres();
        await database.InitializeAsync();
        return database;
    }
}
