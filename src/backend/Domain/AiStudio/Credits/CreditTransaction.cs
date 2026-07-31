namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// An immutable ledger entry recording a single movement in a tenant's credit wallet. The ledger is the
/// audit trail: balance is derived from <see cref="CreditLot"/>s, while every change is journalled here.
/// A single logical operation (e.g. consuming across two lots) produces one entry per lot touched,
/// correlated by <see cref="Reference"/>.
/// </summary>
public sealed class CreditTransaction : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The lot this movement applied to. Null only for movements not bound to a specific lot.</summary>
#pragma warning disable S1144 // EF Core materializes this FK shadow property via the Lot navigation, never via app code
    public int? LotId { get; private set; }
#pragma warning restore S1144

    /// <summary>
    /// Navigation paired with <see cref="LotId"/>. Set (instead of <see cref="LotId"/> directly) when the lot
    /// is being inserted in the same <c>SaveChanges</c> call — EF resolves the FK from the tracked relationship
    /// once the lot's IDENTITY id is assigned, so the two rows can be written in one round-trip.
    /// </summary>
    public CreditLot? Lot { get; private set; }

    public CreditTransactionType Type { get; private set; }

    /// <summary>Signed credit delta: positive for grants (purchase, refund, promo), negative for
    /// consumption/expiry. Decimal so a premium spend records a fractional movement (e.g. -1.5).</summary>
    public decimal Amount { get; private set; }

    /// <summary>Correlation reference (e.g. AI Studio job id, purchase id) tying related entries together.</summary>
    public string? Reference { get; private set; }

    public string? Description { get; private set; }

    private CreditTransaction() { }

    /// <summary>
    /// <paramref name="lot"/> is bound via navigation rather than <see cref="LotId"/> directly — this works
    /// identically whether the lot is already persisted (FK resolved immediately) or being inserted in the
    /// same <c>SaveChanges</c> call (EF resolves the FK from the tracked relationship once the lot's IDENTITY
    /// id is assigned). Pass <c>null</c> only for a movement not bound to any lot.
    /// </summary>
    public static CreditTransaction Create(
        int tenantId,
        CreditLot? lot,
        CreditTransactionType type,
        decimal amount,
        string? reference = null,
        string? description = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);
        if (amount == 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "A ledger entry must move a non-zero amount.");

        return new CreditTransaction
        {
            TenantId = tenantId,
            Lot = lot,
            Type = type,
            Amount = amount,
            Reference = reference,
            Description = description,
        };
    }
}
