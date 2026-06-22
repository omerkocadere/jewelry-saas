using Hangfire;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Infrastructure.Data;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// Marks each active, expired <see cref="CreditLot"/> as <see cref="CreditLotStatus.Expired"/> and journals
/// an Expiry ledger entry for the remaining credits. Runs as a Hangfire recurring job (daily) rather than a
/// per-instance <c>BackgroundService</c>, so in a multi-instance deployment exactly one worker sweeps — the
/// old hosted-service approach would have every instance sweep, risking duplicate Expiry ledger entries.
/// </summary>
/// <remarks>
/// Hangfire resolves this from a per-run DI scope, so the injected <see cref="ApplicationDbContext"/> is scoped
/// to the execution. The global tenant filter is bypassed (no current-user context on the worker). The sweep
/// is idempotent: already-expired lots are filtered out, so a Hangfire retry can never double-forfeit.
/// <see cref="DisableConcurrentExecutionAttribute"/> prevents the startup one-off enqueue (see
/// <c>HangfireExtensions</c>) from overlapping a recurring run on another instance — both would otherwise race
/// on the same rowversion-guarded <see cref="CreditLot"/> rows.
/// </remarks>
[DisableConcurrentExecution(timeoutInSeconds: 5 * 60)]
public sealed partial class CreditExpirySweeper(
    ApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<CreditExpirySweeper> logger
) : ICreditExpirySweeper
{
    private const int MaxConcurrencyRetries = 3;

    public async Task SweepAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxConcurrencyRetries; attempt++)
        {
            try
            {
                await SweepOnceAsync(cancellationToken);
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

    private async Task SweepOnceAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        var expiredLots = await dbContext
            .CreditLots.IgnoreQueryFilters()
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
