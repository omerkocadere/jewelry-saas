using RateAgent.Data;
using RateAgent.Services.Altinkaynak;

namespace RateAgent.Workers;

/// <summary>
/// Background worker that polls Altınkaynak SOAP service
/// and persists rates to database.
/// </summary>
public sealed class AltinkaynakWorker(
    ILogger<AltinkaynakWorker> logger,
    IServiceScopeFactory scopeFactory,
    AltinkaynakFetcher fetcher,
    AltinkaynakOptions options
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "AltinkaynakWorker starting with {Interval}s polling interval...",
            options.PollingIntervalSeconds
        );

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var timer = new PeriodicTimer(
                    TimeSpan.FromSeconds(options.PollingIntervalSeconds)
                );

                // Initial fetch
                await FetchAndSaveAsync(stoppingToken);

                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    await FetchAndSaveAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException ex) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation(ex, "AltinkaynakWorker shutdown requested");
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "AltinkaynakWorker failed, retrying in 5 seconds");

                try
                {
                    await fetcher.DisposeAsync();
                }
                catch
                {
                    // Ignore dispose errors during retry
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        logger.LogInformation("AltinkaynakWorker stopped");
    }

    private async Task FetchAndSaveAsync(CancellationToken ct)
    {
        try
        {
            var rates = await fetcher.FetchRatesAsync(ct);
            if (rates.Count == 0)
                return;

            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<RateAgentDbContext>();

            db.ExchangeRates.AddRange(rates.Select(r => r.ToEntity()));
            await db.SaveChangesAsync(ct);

            logger.LogDebug("Saved {Count} Altinkaynak rates", rates.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutdown
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error in Altinkaynak fetch cycle");
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("AltinkaynakWorker stopping...");
        return base.StopAsync(cancellationToken);
    }
}
