namespace Vairas.ChatBackend;

public static class DependencyInjection
{
    /// <summary>
    /// Registers everything that belongs to the HTTP host: options, serialization, error handling, the OpenAPI
    /// document, the clients of the owners, of the tool server and of the model, the recovery worker, authentication
    /// and authorization, the rate limit, health checks and telemetry. Each concern keeps its own *Configuration
    /// class in <c>Configuration/</c>.
    /// </summary>
    public static IServiceCollection AddApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        return services
            .AddChatOptions(configuration)
            .AddStrictJsonSerialization()
            .AddExceptionHandling()
            .AddOpenApiDocument()
            .AddIntegrations()
            .AddBackgroundWorkers()
            .AddBearerAuthentication()
            .AddChatAuthorization()
            .AddMessageRateLimiting()
            .AddServiceHealthChecks()
            .AddServiceTelemetry(configuration);
    }
}
