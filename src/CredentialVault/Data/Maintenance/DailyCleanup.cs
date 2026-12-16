namespace CredentialVault;

public sealed class DailyCleanup(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<DailyCleanup> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), clock);

        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();

                await scope.ServiceProvider.GetRequiredService<Maintenance>().RunAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError("Scheduled cleanup failed ({Reason}).", VaultLogging.FailureReason(error));
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
