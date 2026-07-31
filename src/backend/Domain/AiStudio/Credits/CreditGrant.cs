namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// Mints a new <see cref="CreditLot"/> for a tenant together with its matching ledger entry — the shared
/// shape behind welcome credits, manual SuperAdmin grants, and package purchases. <c>Reference</c> is
/// deliberately left null: <c>Type</c> + <c>Description</c> already say why the credits were granted, and
/// the <see cref="CreditTransaction.Lot"/> navigation resolves the FK in the same <c>SaveChangesAsync</c> —
/// no round-trip needed to read back the lot's generated id first.
/// </summary>
public static class CreditGrant
{
    public static (CreditLot Lot, CreditTransaction Transaction) Create(
        int tenantId,
        decimal credits,
        DateTimeOffset now,
        int validityDays,
        CreditSource source,
        CreditLotSnapshot snapshot,
        string? description = null
    )
    {
        var lot = CreditLot.Create(tenantId, credits, now, now.AddDays(validityDays), source, snapshot);
        var transaction = CreditTransaction.Create(
            tenantId,
            lot,
            TransactionTypeFor(source),
            credits,
            reference: null,
            description
        );
        return (lot, transaction);
    }

    /// <summary>
    /// The ledger entry type a newly-minted lot's <see cref="CreditSource"/> always pairs with — derived
    /// rather than caller-supplied so a mismatched pair (e.g. <see cref="CreditSource.Purchase"/> ledgered as
    /// <see cref="CreditTransactionType.Expiry"/>) can never be constructed.
    /// </summary>
    private static CreditTransactionType TransactionTypeFor(CreditSource source) =>
        source switch
        {
            CreditSource.Purchase => CreditTransactionType.Purchase,
            CreditSource.Promo => CreditTransactionType.PromoGrant,
            CreditSource.ManualAdjustment => CreditTransactionType.ManualAdjustment,
            CreditSource.Refund => CreditTransactionType.Refund,
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown credit source."),
        };
}
