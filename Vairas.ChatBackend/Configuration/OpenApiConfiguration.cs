namespace Vairas.ChatBackend.Configuration;

public static class OpenApiConfiguration
{
    public static IServiceCollection AddOpenApiDocument(this IServiceCollection services)
    {
        return services.AddOpenApi(options => options.AddDocumentTransformer<ApiDocumentTransformer>());
    }

    /// <summary>The OpenAPI document is served only by local Development and Testing hosts.</summary>
    public static WebApplication MapOpenApiDocument(this WebApplication app)
    {
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment(ConfigurationConstants.TestingEnvironment))
        {
            app.MapOpenApi();
        }

        return app;
    }
}
