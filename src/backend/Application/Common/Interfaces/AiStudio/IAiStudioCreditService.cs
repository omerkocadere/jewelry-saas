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
        int amount,
        string reference,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Returns <paramref name="amount"/> credits to the tenant (e.g. a failed job). Credits go to the
    /// soonest-expiring usable lot so they stay first in line (FIFO-consistent); if no usable lot remains,
    /// a fresh refund lot is minted with its own validity window.
    /// </summary>
    Task<Result> RefundAsync(int tenantId, int amount, string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Refunds whatever is still net-consumed for an operation, computed authoritatively from the ledger
    /// (the single source of truth) rather than from a caller-tracked amount. Sums consumption entries under
    /// <paramref name="consumeReference"/> against refund entries already posted under
    /// <paramref name="refundReference"/>; refunds only the outstanding remainder (posted under
    /// <paramref name="refundReference"/>), or no-ops when nothing remains. Idempotent — safe to call more than
    /// once for the same operation, so a failure handler that runs twice never double-refunds.
    /// </summary>
    Task<Result> RefundConsumedAsync(
        int tenantId,
        string consumeReference,
        string refundReference,
        CancellationToken cancellationToken = default
    );

    /// <summary>Returns the tenant's total usable balance and nearest upcoming expiry.</summary>
    Task<CreditBalanceDto> GetBalanceAsync(int tenantId, CancellationToken cancellationToken = default);
}
