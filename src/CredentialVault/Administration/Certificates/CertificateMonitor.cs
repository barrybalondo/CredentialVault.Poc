namespace CredentialVault;

internal sealed class CertificateMonitor(
    VaultCertificate certificate,
    ReminderHistory history,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<CertificateMonitor> log) : BackgroundService
{
    private int? loggedStage;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1), clock);

        do
        {
            try
            {
                await CheckAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError("Certificate reminder check failed ({Reason}).", VaultLogging.FailureReason(error));
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task CheckAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        if (certificate.ReminderStage(now) is not int stage)
        {
            history.RecordCheck(certificate.Thumbprint);

            return;
        }

        var level = stage == 0 ? LogLevel.Error : LogLevel.Warning;

        if (loggedStage != stage && log.IsEnabled(level))
        {
            log.Log(
                level,
                "Vault encryption certificate {Status}. Expiration {Expiration:u}, days remaining {DaysRemaining}.",
                certificate.Status(now),
                certificate.Expires,
                certificate.DaysRemaining(now));

            loggedStage = stage;
        }

        await using var scope = scopes.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<AdministrationQueries>();
        var mail = scope.ServiceProvider.GetRequiredService<AccountMail>();
        var admins = await queries.CertificateRecipientsAsync(cancellationToken);

        async Task<bool> SendAsync(CertificateRecipient recipient)
        {
            try
            {
                return await mail.SendCertificateReminderAsync(recipient, certificate, now);
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                log.LogError("Certificate reminder failed ({Reason}).", VaultLogging.FailureReason(error));

                return false;
            }
        }

        await history.SendPendingAsync(certificate.Thumbprint, stage, admins, SendAsync, cancellationToken);
    }
}
