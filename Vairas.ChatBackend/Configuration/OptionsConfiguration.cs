namespace Vairas.ChatBackend.Configuration;

/// <summary>Binds and validates every strongly typed options section; invalid required settings fail at startup.</summary>
public static class OptionsConfiguration
{
    public static IServiceCollection AddChatOptions(this IServiceCollection services, IConfiguration configuration)
    {
        AddValidated<DatabaseOptions, DatabaseOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.ConnectionStringsSection)
        );
        AddValidated<JwtOptions, JwtOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.AuthenticationSection)
        );
        AddValidated<DependencyOptions, DependencyOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.DependenciesSection)
        );
        AddValidated<ModelOptions, ModelOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.ModelSection)
        );
        AddValidated<ChatBrowserOptions, ChatBrowserOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.ChatSection)
        );
        AddValidated<ChatOptions, ChatOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.ChatSection)
        );
        AddValidated<PromptOptions, PromptOptionsValidator>(
            services,
            configuration.GetSection(ConfigurationConstants.PromptSection)
        );
        services.AddOptions<McpOptions>().Bind(configuration.GetSection(ConfigurationConstants.McpSection));
        services
            .AddOptions<PersistenceOptions>()
            .Bind(configuration.GetSection(ConfigurationConstants.PersistenceSection));

        // The clients and the repositories take the plain settings objects; hosts and tests may replace them.
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<DependencyOptions>>().Value);
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<ModelOptions>>().Value);
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<McpOptions>>().Value);
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<PersistenceOptions>>().Value);
        services.AddSingleton<IChatSettings, RuntimeChatSettings>();
        return services;
    }

    private static void AddValidated<TOptions, TValidator>(IServiceCollection services, IConfigurationSection section)
        where TOptions : class
        where TValidator : class, IValidateOptions<TOptions>
    {
        services.AddOptions<TOptions>().Bind(section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<TOptions>, TValidator>();
    }
}
