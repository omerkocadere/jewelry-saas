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
    public int? LotId { get; private set; }

    public CreditTransactionType Type { get; private set; }

    /// <summary>Signed credit delta: positive for grants (purchase, refund, promo), negative for consumption/expiry.</summary>
    public int Amount { get; private set; }

    /// <summary>Correlation reference (e.g. AI Studio job id, purchase id) tying related entries together.</summary>
    public string? Reference { get; private set; }

    public string? Description { get; private set; }

    private CreditTransaction() { }

    public static CreditTransaction Create(
        int tenantId,
        int? lotId,
        CreditTransactionType type,
        int amount,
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
            LotId = lotId,
            Type = type,
            Amount = amount,
            Reference = reference,
            Description = description,
        };
    }
}
