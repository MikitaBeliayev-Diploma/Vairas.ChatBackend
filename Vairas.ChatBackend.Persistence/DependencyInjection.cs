namespace Vairas.ChatBackend.Persistence;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the database context, the repositories and the unit of work. The connection string is asked for
    /// when the first context is created, so the host can still change its configuration after this call.
    /// <see cref="PersistenceOptions"/> is registered by the host.
    /// </summary>
    public static IServiceCollection AddPersistence(
        this IServiceCollection services,
        Func<IServiceProvider, string> connectionString
    )
    {
        services.AddDbContext<ChatDbContext>(
            (provider, options) => options.UseNpgsql(connectionString(provider), ChatDbContext.Enums)
        );
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IChatMessageRepository, ChatMessageRepository>();
        services.AddScoped<IAssistantRunRepository, AssistantRunRepository>();
        services.AddScoped<IToolInvocationRepository, ToolInvocationRepository>();
        services.AddScoped<IActionConfirmationRepository, ActionConfirmationRepository>();
        services.AddScoped<IModelDeploymentRepository, ModelDeploymentRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        return services;
    }
}
