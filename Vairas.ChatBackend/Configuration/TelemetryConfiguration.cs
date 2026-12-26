namespace Vairas.ChatBackend.Configuration;

public static class TelemetryConfiguration
{
    public static IServiceCollection AddServiceTelemetry(this IServiceCollection services, IConfiguration configuration)
    {
        // Without a collector address the traces and metrics are collected but sent nowhere.
        var exportToCollector = !string.IsNullOrWhiteSpace(configuration[ConfigurationConstants.OtlpEndpointKey]);
        services
            .AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(TelemetryConstants.ServiceName))
            .WithTracing(tracing =>
            {
                tracing.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (exportToCollector)
                {
                    tracing.AddOtlpExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
                if (exportToCollector)
                {
                    metrics.AddOtlpExporter();
                }
            });
        return services;
    }
}
