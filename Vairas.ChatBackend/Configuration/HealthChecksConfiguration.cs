namespace Vairas.ChatBackend.Configuration;

public static class HealthChecksConfiguration
{
    private const string DatabaseCheckName = "database";
    private const string ReadyTag = "ready";

    public static IServiceCollection AddServiceHealthChecks(this IServiceCollection services)
    {
        services
            .AddHealthChecks()
            .AddDbContextCheck<ChatDbContext>(
                DatabaseCheckName,
                tags: [ReadyTag],
                customTestQuery: CanReadEveryTableAsync
            );
        return services;
    }

    /// <summary>
    /// Ready means the migrations are applied and the service may read its tables, not only that a connection
    /// opens. The results are not used: a missing table or a lost grant makes a query throw. No school is selected
    /// here, so row-level security shows these queries no conversation.
    /// </summary>
    private static async Task<bool> CanReadEveryTableAsync(ChatDbContext db, CancellationToken ct)
    {
        await db.Conversations.AnyAsync(ct);
        await db.Messages.AnyAsync(ct);
        await db.Runs.AnyAsync(ct);
        await db.ToolInvocations.AnyAsync(ct);
        await db.ActionConfirmations.AnyAsync(ct);
        await db.ModelDeployments.AnyAsync(ct);
        return true;
    }

    public static WebApplication MapServiceHealthChecks(this WebApplication app)
    {
        app.MapHealthChecks($"{ApiConstants.HealthPathPrefix}/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks(
            $"{ApiConstants.HealthPathPrefix}/ready",
            new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadyTag) }
        );
        return app;
    }
}
