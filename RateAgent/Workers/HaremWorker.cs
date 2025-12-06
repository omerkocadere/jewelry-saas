using RateAgent.Data;
using RateAgent.Models;
using RateAgent.Services.Harem;

namespace RateAgent.Workers;

/// <summary>
/// Background worker that manages Harem WebSocket connection
/// and persists received rates to database.
/// </summary>
public sealed class HaremWorker(ILogger<HaremWorker> logger, IServiceScopeFactory scopeFactory, HaremFetcher fetcher)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("HaremWorker starting...");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await fetcher.ConnectAsync(stoppingToken);

                await foreach (var rate in fetcher.RateReader.ReadAllAsync(stoppingToken))
                {
                    var batch = new List<RateData> { rate };
                    var batchDeadline = DateTimeOffset.UtcNow.AddSeconds(1);

                    // Collect rates for 1 second or until batch size limit reached
                    while (DateTimeOffset.UtcNow < batchDeadline && batch.Count < 100)
                    {
                        if (fetcher.RateReader.TryRead(out var nextRate))
                        {
                            batch.Add(nextRate);
                        }
                        else
                        {
                            await Task.Delay(10, stoppingToken); // Small delay to avoid tight loop
                        }
                    }

                    // Save batch
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<RateAgentDbContext>();

                    db.ExchangeRates.AddRange(batch.Select(r => r.ToEntity()));
                    await db.SaveChangesAsync(stoppingToken);

                    logger.LogDebug("Saved {Count} Harem rates", batch.Count);
                }
            }
            catch (OperationCanceledException ex) when (stoppingToken.IsCancellationRequested)
            {
                logger.LogInformation(ex, "HaremWorker shutdown requested");
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "HaremWorker failed, retrying in 5 seconds");

                try
                {
                    await fetcher.DisposeAsync();
                }
                catch (Exception disposeEx)
                {
                    // Ignore dispose errors during retry, but log for diagnostics
                    logger.LogDebug(disposeEx, "Exception during fetcher.DisposeAsync in retry loop");
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        logger.LogInformation("HaremWorker stopped");
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("HaremWorker stopping...");

        try
        {
            await base.StopAsync(cancellationToken);
        }
        catch (AggregateException ex) when (ex.InnerException is InvalidOperationException)
        {
            // SocketIOClient library bug: throws when task is cancelled during shutdown
            logger.LogWarning(ex, "Ignored expected SocketIO cancellation error during stop");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error during HaremWorker stop");
        }
    }
}
