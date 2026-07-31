using KuyumSmart.Application.AiStudio.Credits.Common;

namespace KuyumSmart.Application.Common.Interfaces.AiStudio;

/// <summary>
/// Tenant credit wallet operations. The single seam the AI Studio render pipeline uses to charge for
/// generation: it consumes credits before rendering and refunds on failure. FIFO by lot expiry.
/// </summary>
public interface IAiStudioCreditService
{
    /// <summary>
    /// Deducts <paramref name="amount"/> credits from the tenant's usable lots, soonest-expiring first.
    /// Atomic: either the full amount is taken across one or more lots, or nothing changes.
    /// Returns <c>InsufficientBalance</c> when the usable balance is below <paramref name="amount"/>.
    /// Retries on optimistic-concurrency conflicts; surfaces <c>ConcurrencyConflict</c> if retries are exhausted.
    /// </summary>
    Task<Result> ConsumeAsync(
        int tenantId,
        decimal amount,
        string reference,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Refunds an operation's outstanding net consumption, computed authoritatively from the ledger (the single
    /// source of truth) rather than from a caller-tracked amount. Sums consumption entries under
    /// <paramref name="consumeReference"/> against refund entries already posted under <paramref name="refundReference"/>.
    /// Omit <paramref name="amount"/> to refund the full outstanding remainder (a failure-handler netting
    /// refund); pass it to cap the refund (per-variation partial refunds on a partially-failed render) — either
    /// way the refund never exceeds what's actually outstanding, so the two call shapes compose against the same
    /// ledger rather than stacking. No-ops when nothing remains. Idempotent — safe to call more than once for the
    /// same operation, so a failure handler that runs twice never double-refunds.
    /// </summary>
    Task<Result> RefundConsumedAsync(
        int tenantId,
        string consumeReference,
        string refundReference,
        decimal? amount = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Returns the tenant's total usable balance and nearest upcoming expiry.</summary>
    Task<CreditBalanceDto> GetBalanceAsync(int tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fail-fast pre-check at job creation: does the tenant currently have at least <paramref name="amount"/>
    /// usable credits? Does NOT charge — a pass here can still lose a race to another job started in between,
    /// which is fine, since the actual charge at render time (<see cref="ConsumeAsync"/>) is the authoritative
    /// gate and re-checks the balance itself. This only lets job creation reject an obviously unaffordable
    /// request before any upload/storage work runs.
    /// </summary>
    Task<Result> EnsureSufficientBalanceAsync(int tenantId, decimal amount, CancellationToken cancellationToken = default);
}
