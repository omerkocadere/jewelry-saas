using Hangfire;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Expires each active <see cref="CreditLot"/> that's past its expiry date and logs the forfeited credits
/// as an Expiry ledger entry. Runs as a daily Hangfire job, not a per-instance <c>BackgroundService</c>,
/// so only one worker ever runs this — even with multiple app instances — avoiding duplicate ledger entries.
/// </summary>
/// <remarks>
/// Runs in the platform scope and reads every tenant's lots by saying so (<c>AcrossTenants()</c>). Safe to run twice:
/// already-expired lots are skipped, so a retry can't double-charge. <see cref="DisableConcurrentExecutionAttribute"/>
/// stops the startup one-off run (see <see cref="RecurringJobsKeeper"/>) from overlapping the scheduled daily run —
/// scheduled by this type, so Hangfire sees the attribute.
/// </remarks>
[DisableConcurrentExecution(timeoutInSeconds: 5 * 60)]
public sealed partial class CreditExpirySweeper(
    IDataScopeRunner scopes,
    TimeProvider timeProvider,
    ILogger<CreditExpirySweeper> logger
)
{
    public const string RecurringJobId = "credit-lot-expiry";

    private const int MaxConcurrencyRetries = 3;

    public Task SweepAsync(CancellationToken cancellationToken) =>
        scopes.InPlatformAsync(services =>
            SweepWithRetriesAsync(services.GetRequiredService<ApplicationDbContext>(), cancellationToken)
        );

    private async Task SweepWithRetriesAsync(ApplicationDbContext dbContext, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxConcurrencyRetries; attempt++)
        {
            try
            {
                await SweepOnceAsync(dbContext, cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException)
            {
                // A live ConsumeAsync/RefundAsync changed a lot's rowversion between our read and our
                // SaveChanges (same hazard CreditWalletService.RetryOnConcurrencyAsync guards against).
                // Clear() detaches the stale entities so the next attempt re-reads a fresh snapshot.
                dbContext.ChangeTracker.Clear();
            }
            catch (Exception ex)
            {
                LogSweepFailed(ex);
                throw;
            }
        }

        LogConcurrencyExhausted();
        throw new CreditExpirySweepConcurrencyException();
    }

    private async Task SweepOnceAsync(ApplicationDbContext dbContext, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        var expiredLots = await dbContext
            .CreditLots.AcrossTenants()
            .Where(l => l.Status == CreditLotStatus.Active && l.ExpiresAt <= now)
            .ToListAsync(cancellationToken);

        if (expiredLots.Count == 0)
            return;

        foreach (var lot in expiredLots)
        {
            var forfeited = lot.Expire();
            if (forfeited > 0)
            {
                dbContext.CreditTransactions.Add(
                    CreditTransaction.Create(
                        lot.TenantId,
                        lot,
                        CreditTransactionType.Expiry,
                        -forfeited,
                        reference: $"expiry:{lot.Id}"
                    )
                );
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        LogLotsExpired(expiredLots.Count);
    }

    [LoggerMessage(LogLevel.Information, "CreditExpirySweeper: expired {Count} credit lot(s).")]
    private partial void LogLotsExpired(int count);

    [LoggerMessage(
        LogLevel.Warning,
        "CreditExpirySweeper: concurrency conflict exhausted retries; sweep skipped this run."
    )]
    private partial void LogConcurrencyExhausted();

    [LoggerMessage(LogLevel.Error, "CreditExpirySweeper: sweep failed.")]
    private partial void LogSweepFailed(Exception ex);
}

/// <summary>Thrown when <see cref="CreditExpirySweeper"/> exhausts its concurrency-conflict retries for a run.</summary>
/// <remarks>Surfaces the run as failed in the Hangfire dashboard instead of silently skipping the sweep.</remarks>
public sealed class CreditExpirySweepConcurrencyException()
    : Exception("Credit expiry sweep exhausted retries due to repeated concurrency conflicts.");
