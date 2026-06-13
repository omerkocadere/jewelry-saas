using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Infrastructure.Data;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Tenant credit wallet. Balance lives in <see cref="CreditLot"/>s; every movement is journalled to
/// <see cref="CreditTransaction"/>. Consumption is FIFO by lot expiry and atomic — guarded against
/// concurrent double-spend by the lots' <c>rowversion</c> token with bounded retry-on-conflict.
/// </summary>
/// <remarks>
/// Lives in Infrastructure (not Application) because it needs <see cref="Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker.Clear"/>
/// to discard a failed attempt before retrying — that surface is not exposed by <c>IApplicationDbContext</c>.
/// Queries use <see cref="EntityFrameworkQueryableExtensions.IgnoreQueryFilters"/> with an explicit
/// <c>TenantId</c> predicate so the wallet works the same whether called from a request scope or a
/// background job (which has no ambient tenant context).
/// </remarks>
public sealed partial class CreditWalletService(
    ApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<CreditWalletService> logger
) : IAiStudioCreditService
{
    private const int MaxConcurrencyRetries = 3;

    public async Task<Result> ConsumeAsync(
        int tenantId,
        int amount,
        string reference,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        return await RetryOnConcurrencyAsync(
            tenantId,
            amount,
            async ct =>
            {
                var now = timeProvider.GetUtcNow();

                var lots = await ActiveLots(tenantId, now).Where(l => l.RemainingCredits > 0).ToListAsync(ct);

                var available = lots.Sum(l => l.RemainingCredits);
                if (available < amount)
                    return Result.Failure(CreditErrors.InsufficientBalance(amount, available));

                var remaining = amount;
                foreach (var lot in lots)
                {
                    if (remaining == 0)
                        break;

                    var taken = lot.ConsumeUpTo(remaining);
                    if (taken == 0)
                        continue;

                    remaining -= taken;
                    dbContext.CreditTransactions.Add(
                        CreditTransaction.Create(tenantId, lot.Id, CreditTransactionType.Consumption, -taken, reference)
                    );
                }

                await dbContext.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken
        );
    }

    public async Task<Result> RefundAsync(
        int tenantId,
        int amount,
        string reference,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        return await RetryOnConcurrencyAsync(
            tenantId,
            amount,
            async ct =>
            {
                var now = timeProvider.GetUtcNow();

                // Return credits to the soonest-expiring usable lot so they stay first in line (FIFO consistent).
                var lot = await ActiveLots(tenantId, now).FirstOrDefaultAsync(ct);

                if (lot is null)
                {
                    // No usable lot remains — mint a fresh refund lot.
                    // Two saves are required: the lot's IDENTITY Id is not populated until the first SaveChanges,
                    // and the transaction record needs that Id. Both are wrapped in a transaction to prevent a
                    // partial write (lot committed, transaction record missing) on failure between the two saves.
                    var refundLot = CreditLot.CreateRefundLot(tenantId, amount, now);
                    dbContext.CreditLots.Add(refundLot);

                    await using var tx = await dbContext.Database.BeginTransactionAsync(ct);
                    await dbContext.SaveChangesAsync(ct); // assigns refundLot.Id for the ledger entry
                    dbContext.CreditTransactions.Add(
                        CreditTransaction.Create(
                            tenantId,
                            refundLot.Id,
                            CreditTransactionType.Refund,
                            amount,
                            reference
                        )
                    );
                    await dbContext.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return Result.Success();
                }

                lot.Refund(amount);
                dbContext.CreditTransactions.Add(
                    CreditTransaction.Create(tenantId, lot.Id, CreditTransactionType.Refund, amount, reference)
                );
                await dbContext.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken
        );
    }

    public async Task<CreditBalanceDto> GetBalanceAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        var lots = await ActiveLots(tenantId, now)
            .Where(l => l.RemainingCredits > 0)
            .Select(l => new CreditLotSummaryDto(l.RemainingCredits, l.ExpiresAt))
            .ToListAsync(cancellationToken);

        var total = lots.Sum(l => l.RemainingCredits);
        return new CreditBalanceDto(total, lots);
    }

    /// <summary>
    /// Retries <paramref name="attempt"/> up to <see cref="MaxConcurrencyRetries"/> times on
    /// <see cref="DbUpdateConcurrencyException"/>, clearing the change tracker between retries so
    /// each pass re-reads a fresh snapshot from the database.
    /// </summary>
    private async Task<Result> RetryOnConcurrencyAsync(
        int tenantId,
        int amount,
        Func<CancellationToken, Task<Result>> attempt,
        CancellationToken cancellationToken
    )
    {
        for (var i = 0; i < MaxConcurrencyRetries; i++)
        {
            try
            {
                return await attempt(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another operation changed a lot we touched; discard our attempt and re-read on the next pass.
                dbContext.ChangeTracker.Clear();
            }
        }

        LogConcurrencyExhausted(tenantId, amount);
        return Result.Failure(CreditErrors.ConcurrencyConflict);
    }

    /// <summary>
    /// Returns an ordered, tenant-scoped <see cref="IQueryable{CreditLot}"/> for lots that are active
    /// and not yet expired. Does NOT filter by <c>RemainingCredits &gt; 0</c> — callers add that predicate
    /// when they need only non-empty lots (consume/balance); <c>RefundAsync</c> intentionally omits it
    /// so it can refund into a depleted lot and reactivate it.
    /// </summary>
    private IQueryable<CreditLot> ActiveLots(int tenantId, DateTimeOffset now) =>
        dbContext
            .CreditLots.IgnoreQueryFilters()
            .Where(l => l.TenantId == tenantId && l.Status == CreditLotStatus.Active && l.ExpiresAt > now)
            .OrderBy(l => l.ExpiresAt)
            .ThenBy(l => l.Id);

    [LoggerMessage(
        LogLevel.Warning,
        "Credit wallet concurrency conflict exhausted retries for tenant {TenantId} (amount {Amount})."
    )]
    private partial void LogConcurrencyExhausted(int tenantId, int amount);
}
