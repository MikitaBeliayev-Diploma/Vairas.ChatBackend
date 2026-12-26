namespace Vairas.ChatBackend.Configuration;

public static class IntegrationsConfiguration
{
    /// <summary>
    /// Registers what the assistant reaches outside this service: the owners of the data, the tool server and the
    /// model. The typed clients share two named HTTP clients, so the timeout and the ban on redirects are set once
    /// for each destination.
    /// </summary>
    public static IServiceCollection AddIntegrations(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IWorkloadTokens, WorkloadTokens>();
        services
            .AddHttpClient(IntegrationConstants.OwnersClientName, http =>
                http.Timeout = IntegrationConstants.OwnerTimeout
            )
            // A redirect would send the bearer token to an address the service did not choose.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .AddTypedClient<OwnerTransport>()
            .AddTypedClient<DelegationClient>();

        services.AddTransient<McpResponseLimit>();
        services
            .AddHttpClient(IntegrationConstants.McpClientName, http => http.Timeout = IntegrationConstants.McpTimeout)
            .AddHttpMessageHandler<McpResponseLimit>()
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .AddTypedClient<IMcpTools, McpTools>()
            .AddTypedClient<ILessonActionDispatcher, LessonActionDispatcher>();

        services.AddScoped<IChatOwners, ChatOwners>();
        services.AddSingleton<ISystemPrompt, PromptLibrary>();
        services.AddSingleton<IModelAdapter, AzureModelAdapter>();
        return services;
    }
}
