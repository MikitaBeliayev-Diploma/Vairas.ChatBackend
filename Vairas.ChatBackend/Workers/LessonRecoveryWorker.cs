namespace Vairas.ChatBackend.Workers;

/// <summary>
/// Every few seconds asks the owner what became of the lesson actions that were sent to it and whose outcome is not
/// stored yet.
/// </summary>
public sealed class LessonRecoveryWorker(IServiceScopeFactory scopes, ILogger<LessonRecoveryWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                // The next tick tries again. The whole exception is logged so that the cause can be found.
                logger.LogWarning(exception, "Lesson recovery scan failed");
            }
        }
    }

    private async Task ScanAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (!scope.ServiceProvider.GetRequiredService<IChatSettings>().Current.RecoveryWorkerEnabled)
        {
            return;
        }

        await scope.ServiceProvider.GetRequiredService<ILessonExecutionService>().ReconcileAsync(ct);
    }
}
