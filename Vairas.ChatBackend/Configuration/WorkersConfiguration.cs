namespace Vairas.ChatBackend.Configuration;

public static class WorkersConfiguration
{
    public static IServiceCollection AddBackgroundWorkers(this IServiceCollection services)
    {
        services.AddHostedService<LessonRecoveryWorker>();
        return services;
    }
}
