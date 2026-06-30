using KuyumSmart.Application.AiStudio.Credits.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Infrastructure.Services.AiStudio;

/// <summary>
/// Tenant credit wallet. Balance lives in <see cref="CreditLot"/>s; every movement is journalled to
/// <see cref="CreditTransaction"/>. Consumption is FIFO by lot expiry and atomic — guarded against
/// concurrent double-spend by the lots' <c>rowversion</c> token with bounded retry-on-conflict.
/// </summary>
/// <remarks>
/// Each operation runs against its OWN short-lived <see cref="ApplicationDbContext"/>, resolved from a fresh DI
/// scope. That isolation is deliberate: the wallet is a self-contained transactional boundary, so its
/// <c>SaveChanges</c> persists only wallet entities — never whatever the caller happens to be tracking — and its
/// retry path can <see cref="Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker.Clear"/> a stale snapshot
/// between attempts (the house retry-on-concurrency idiom, shared with <c>CreditExpirySweeper</c> and
/// <c>ExecuteInTransactionAsync</c>) without ever detaching a caller's entities (e.g. the background runner's job).
/// Queries use <see cref="EntityFrameworkQueryableExtensions.IgnoreQueryFilters"/> with an explicit
/// <c>TenantId</c> predicate so the wallet behaves identically from a request scope or a background job
/// (which has no ambient tenant context).
/// </remarks>
public sealed partial class CreditWalletService(
    IServiceScopeFactory scopeFactory,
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

        return await WithRetryAsync(
            tenantId,
            amount,
            async (db, ct) =>
            {
                var lots = await ActiveLots(db, tenantId).Where(l => l.RemainingCredits > 0).ToListAsync(ct);

                var available = lots.Sum(l => l.RemainingCredits);
                if (available < amount)
                    return Result.Failure(CreditErrors.InsufficientBalance(amount, available));

                // Drain lots in expiry order until the charge is covered. Lots are pre-filtered to
                // RemainingCredits > 0, so every ConsumeUpTo here takes a positive slice.
                var remaining = amount;
                foreach (var lot in lots)
                {
                    if (remaining == 0)
                        break;

                    var taken = lot.ConsumeUpTo(remaining);
                    remaining -= taken;
                    db.CreditTransactions.Add(
                        CreditTransaction.Create(tenantId, lot, CreditTransactionType.Consumption, -taken, reference)
                    );
                }

                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken
        );
    }

    public async Task<Result> RefundConsumedAsync(
        int tenantId,
        string consumeReference,
        string refundReference,
        CancellationToken cancellationToken = default
    )
    {
        // The ledger is authoritative: sum every movement tied to this operation. Consumption entries are
        // negative, refund entries positive, so the signed total is the net still owed back to the tenant.
        // Querying both references (not a caller-supplied amount) keeps this correct even when a denormalized
        // "charged" field never persisted, and idempotent — a second call sees its own refund and nets to 0.
        var net = await WithContextAsync(
            (db, ct) =>
                db
                    .CreditTransactions.IgnoreQueryFilters()
                    .Where(t =>
                        t.TenantId == tenantId && (t.Reference == consumeReference || t.Reference == refundReference)
                    )
                    .SumAsync(t => t.Amount, ct),
            cancellationToken
        );

        var outstanding = Math.Max(-net, 0);
        return outstanding == 0
            ? Result.Success()
            : await RefundAsync(tenantId, outstanding, refundReference, cancellationToken);
    }

    public async Task<CreditBalanceDto> GetBalanceAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        var lots = await WithContextAsync(
            (db, ct) =>
                ActiveLots(db, tenantId)
                    .Where(l => l.RemainingCredits > 0)
                    .Select(l => new CreditLotSummaryDto(l.RemainingCredits, l.ExpiresAt))
                    .ToListAsync(ct),
            cancellationToken
        );

        return new CreditBalanceDto(lots.Sum(l => l.RemainingCredits), lots);
    }

    /// <summary>
    /// Returns <paramref name="amount"/> credits to the tenant. Credits land on the soonest-expiring usable lot so
    /// they stay first in line (FIFO-consistent); if none remain, a fresh refund lot is minted carrying the amount.
    /// Private primitive behind <see cref="RefundConsumedAsync"/>, which guarantees a positive amount.
    /// </summary>
    private Task<Result> RefundAsync(int tenantId, int amount, string reference, CancellationToken cancellationToken) =>
        WithRetryAsync(
            tenantId,
            amount,
            async (db, ct) =>
            {
                var lot = await ActiveLots(db, tenantId).FirstOrDefaultAsync(ct);
                if (lot is null)
                {
                    // No usable lot remains — mint one already carrying the refunded amount.
                    lot = CreditLot.CreateRefundLot(tenantId, amount, timeProvider.GetUtcNow());
                    db.CreditLots.Add(lot);
                }
                else
                {
                    lot.Refund(amount);
                }

                // FK resolves from the tracked lot navigation, so one SaveChanges persists both — no transaction needed.
                db.CreditTransactions.Add(
                    CreditTransaction.Create(tenantId, lot, CreditTransactionType.Refund, amount, reference)
                );
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken
        );

    /// <summary>
    /// Runs <paramref name="attempt"/> against the wallet's own isolated context, retrying up to
    /// <see cref="MaxConcurrencyRetries"/> times on <see cref="DbUpdateConcurrencyException"/>. A concurrent writer
    /// (another job or purchase) can bump a lot's rowversion between our read and our SaveChanges; EF then re-sends
    /// the same <c>WHERE rowversion = &lt;old&gt;</c> and a tracking re-query would hand back the same stale instances
    /// (identity resolution), so <c>ChangeTracker.Clear()</c> detaches them and the next pass re-reads fresh. This is
    /// the house retry-on-concurrency idiom (<c>CreditExpirySweeper</c>, <c>ExecuteInTransactionAsync</c>); the nuclear
    /// Clear is safe here precisely because the context is private to this operation.
    /// </summary>
    private Task<Result> WithRetryAsync(
        int tenantId,
        int amount,
        Func<ApplicationDbContext, CancellationToken, Task<Result>> attempt,
        CancellationToken cancellationToken
    ) =>
        WithContextAsync(
            async (db, ct) =>
            {
                for (var i = 0; i < MaxConcurrencyRetries; i++)
                {
                    try
                    {
                        return await attempt(db, ct);
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        db.ChangeTracker.Clear();
                    }
                }

                LogConcurrencyExhausted(tenantId, amount);
                return Result.Failure(CreditErrors.ConcurrencyConflict);
            },
            cancellationToken
        );

    /// <summary>Runs <paramref name="work"/> against a fresh, wallet-owned <see cref="ApplicationDbContext"/> from its
    /// own DI scope — the single isolation seam every operation shares.</summary>
    private async Task<T> WithContextAsync<T>(
        Func<ApplicationDbContext, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken
    )
    {
        // CreateAsyncScope + await using: ApplicationDbContext is IAsyncDisposable, so the scope must dispose
        // asynchronously (a sync `using` would force the context's synchronous Dispose path).
        await using var scope = scopeFactory.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(), cancellationToken);
    }

    /// <summary>
    /// Tenant-scoped, expiry-ordered lots that are <see cref="CreditLotStatus.Active"/> and not yet expired.
    /// A lot flips to <see cref="CreditLotStatus.Depleted"/> the instant it drains to zero, so every Active lot here
    /// already has <c>RemainingCredits &gt; 0</c>; consume/balance still add that predicate explicitly for clarity.
    /// Refund takes the soonest-expiring lot from this set to top up (restoring the original FIFO expiry), or mints a
    /// fresh refund lot when none is active — it does not resurrect Depleted/Expired lots.
    /// </summary>
    private IQueryable<CreditLot> ActiveLots(ApplicationDbContext db, int tenantId)
    {
        var now = timeProvider.GetUtcNow();
        return db
            .CreditLots.IgnoreQueryFilters()
            .Where(l => l.TenantId == tenantId && l.Status == CreditLotStatus.Active && l.ExpiresAt > now)
            .OrderBy(l => l.ExpiresAt)
            .ThenBy(l => l.Id);
    }

    [LoggerMessage(
        LogLevel.Warning,
        "Credit wallet concurrency conflict exhausted retries for tenant {TenantId} (amount {Amount})."
    )]
    private partial void LogConcurrencyExhausted(int tenantId, int amount);
}
