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
    // ============================================================
    // Fields & constants
    // ============================================================

    private const int MaxConcurrencyRetries = 3;

    // ============================================================
    // Consume & refund
    // ============================================================

    public async Task<Result> ConsumeAsync(
        int tenantId,
        decimal amount,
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
                var lots = await UsableLots(db, tenantId).ToListAsync(ct);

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
        decimal? amount = null,
        CancellationToken cancellationToken = default
    )
    {
        if (amount is { } requestedAmount)
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedAmount);

        // ONE retry scope for the ledger read AND the refund write: the outstanding net is recomputed on every
        // concurrency retry, so a stale cap can never be applied — and a refund costs one context, not two.
        // The amount passed to WithRetryAsync is a log label only (0 = "net the full remainder").
        return await WithRetryAsync(
            tenantId,
            amount ?? 0,
            async (db, ct) =>
            {
                // The operation's net still owed back to the tenant, computed from the ledger — the single
                // authoritative source. Consumption entries are negative, refund entries positive, so the signed
                // total over both references is the net; querying the ledger (not a caller-supplied amount) keeps
                // refunds correct even when a denormalized "charged" field never persisted, and idempotent — a
                // repeat call sees its own refund and nets to 0. A capped call (per-variation partial refund)
                // never refunds more than that net; omitting amount nets the full remainder (a failure-handler
                // refund). Both post under refundReference, the same reference either shape reads — so a later
                // call always sees what an earlier one already refunded and only nets the remainder.
                var net = await db
                    .CreditTransactions.IgnoreQueryFilters()
                    .Where(t =>
                        t.TenantId == tenantId && (t.Reference == consumeReference || t.Reference == refundReference)
                    )
                    .SumAsync(t => t.Amount, ct);
                var outstanding = Math.Max(-net, 0);
                var toRefund = Math.Min(amount ?? outstanding, outstanding);
                if (toRefund == 0)
                    return Result.Success();

                // Credits land on the soonest-expiring usable lot so they stay first in line (FIFO-consistent);
                // if none remain, a fresh refund lot is minted carrying the amount. Depleted/Expired lots are
                // never resurrected.
                var lot = await ActiveLots(db, tenantId).FirstOrDefaultAsync(ct);
                if (lot is null)
                {
                    lot = CreditLot.CreateRefundLot(tenantId, toRefund, timeProvider.GetUtcNow());
                    db.CreditLots.Add(lot);
                }
                else
                {
                    lot.Refund(toRefund);
                }

                // FK resolves from the tracked lot navigation, so one SaveChanges persists both — no transaction needed.
                db.CreditTransactions.Add(
                    CreditTransaction.Create(tenantId, lot, CreditTransactionType.Refund, toRefund, refundReference)
                );
                await db.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken
        );
    }

    // ============================================================
    // Balance queries
    // ============================================================

    public async Task<CreditBalanceDto> GetBalanceAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        var lots = await WithContextAsync(
            (db, ct) =>
                UsableLots(db, tenantId)
                    .Select(l => new CreditLotSummaryDto(l.RemainingCredits, l.ExpiresAt))
                    .ToListAsync(ct),
            cancellationToken
        );

        return new CreditBalanceDto(lots.Sum(l => l.RemainingCredits), lots);
    }

    public async Task<Result> EnsureSufficientBalanceAsync(
        int tenantId,
        decimal amount,
        CancellationToken cancellationToken = default
    )
    {
        // A single SQL SUM — this fail-fast check only needs the total, not GetBalanceAsync's per-lot
        // CreditLotSummaryDto projection (that shape exists for the balance display, not this comparison).
        var total = await WithContextAsync(
            (db, ct) => UsableLots(db, tenantId).SumAsync(l => l.RemainingCredits, ct),
            cancellationToken
        );

        return total >= amount ? Result.Success() : Result.Failure(CreditErrors.InsufficientBalance(amount, total));
    }

    // ============================================================
    // Concurrency & context plumbing
    // ============================================================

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
        decimal amount,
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

    // ============================================================
    // Lot queries
    // ============================================================

    /// <summary>
    /// Tenant-scoped, expiry-ordered lots that are <see cref="CreditLotStatus.Active"/> and not yet expired.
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

    /// <summary>
    /// The spendable slice of <see cref="ActiveLots"/> — the ONE definition of "credits that count toward the
    /// balance", shared by consume, balance and the fail-fast check. A lot flips to
    /// <see cref="CreditLotStatus.Depleted"/> the instant it drains to zero, so every Active lot already has
    /// <c>RemainingCredits &gt; 0</c> — the predicate is belt-and-braces against that invariant ever loosening,
    /// spelled once here instead of at every query site.
    /// </summary>
    private IQueryable<CreditLot> UsableLots(ApplicationDbContext db, int tenantId) =>
        ActiveLots(db, tenantId).Where(l => l.RemainingCredits > 0);

    // ============================================================
    // Logging
    // ============================================================

    [LoggerMessage(
        LogLevel.Warning,
        "Credit wallet concurrency conflict exhausted retries for tenant {TenantId} (amount {Amount})."
    )]
    private partial void LogConcurrencyExhausted(int tenantId, decimal amount);
}
