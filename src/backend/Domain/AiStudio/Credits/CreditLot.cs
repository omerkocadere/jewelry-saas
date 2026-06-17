namespace KuyumSmart.Domain.AiStudio.Credits;

/// <summary>
/// A batch of credits acquired by a tenant in a single event (purchase, promo, manual grant, or refund).
/// Lots are the source of truth for the wallet balance: the tenant's balance is the sum of
/// <see cref="RemainingCredits"/> across all <see cref="CreditLotStatus.Active"/> lots.
/// Consumption is FIFO by <see cref="ExpiresAt"/> (soonest-expiring first) so credits are spent before they lapse.
/// </summary>
public sealed class CreditLot : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>Credits granted when the lot was created. Immutable.</summary>
    public int InitialCredits { get; private set; }

    /// <summary>Credits still available to consume. Never negative.</summary>
    public int RemainingCredits { get; private set; }

    public DateTimeOffset PurchasedAt { get; private set; }

    /// <summary>Instant after which unused credits are forfeited.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public CreditLotStatus Status { get; private set; }

    public CreditSource Source { get; private set; }

    /// <summary>Snapshot of the package name at purchase time (packages are editable later).</summary>
    public string PackageNameSnapshot { get; private set; } = string.Empty;

    /// <summary>Snapshot of the effective per-credit price (USD) at purchase time. 0 for promo/refund grants.</summary>
    public decimal UnitPriceSnapshot { get; private set; }

    /// <summary>Optional link to a recorded payment. Null for promo/manual/refund lots.</summary>
    public int? PaymentId { get; private set; }

    /// <summary>
    /// SQL Server <c>rowversion</c> optimistic-concurrency token. Guards against lost updates when
    /// two operations consume from the same lot concurrently — the second <c>SaveChanges</c> throws
    /// <see cref="Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException"/> and is retried by the wallet service.
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    private CreditLot() { }

    public static CreditLot Create(
        int tenantId,
        int credits,
        DateTimeOffset purchasedAt,
        DateTimeOffset expiresAt,
        CreditSource source,
        CreditLotSnapshot snapshot
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(credits);
        ArgumentOutOfRangeException.ThrowIfNegative(snapshot.UnitPrice);
        if (expiresAt <= purchasedAt)
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "Expiry must be after the purchase instant.");

        return new CreditLot
        {
            TenantId = tenantId,
            InitialCredits = credits,
            RemainingCredits = credits,
            PurchasedAt = purchasedAt,
            ExpiresAt = expiresAt,
            Status = CreditLotStatus.Active,
            Source = source,
            PackageNameSnapshot = snapshot.PackageName,
            UnitPriceSnapshot = snapshot.UnitPrice,
            PaymentId = snapshot.PaymentId,
        };
    }

    /// <summary>
    /// Deducts up to <paramref name="amount"/> credits from this lot and returns the amount actually taken
    /// (<c>min(amount, RemainingCredits)</c>). Marks the lot <see cref="CreditLotStatus.Depleted"/> when it hits zero.
    /// Used by the wallet service to spread a single consumption across multiple lots.
    /// </summary>
    public int ConsumeUpTo(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        var taken = Math.Min(amount, RemainingCredits);
        RemainingCredits -= taken;
        if (RemainingCredits == 0)
            Status = CreditLotStatus.Depleted;

        return taken;
    }

    /// <summary>Returns credits to this lot (e.g. a failed job refund). Reactivates a depleted lot.</summary>
    public void Refund(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        RemainingCredits += amount;
        if (Status == CreditLotStatus.Depleted && RemainingCredits > 0)
            Status = CreditLotStatus.Active;
    }

    /// <summary>
    /// Forfeits all remaining credits and marks the lot expired. Returns the number of credits forfeited,
    /// which the caller records as an Expiry ledger entry.
    /// </summary>
    public int Expire()
    {
        var forfeited = RemainingCredits;
        RemainingCredits = 0;
        Status = CreditLotStatus.Expired;
        return forfeited;
    }

    /// <summary>True when the lot can still be consumed at <paramref name="now"/>.</summary>
    public bool IsUsable(DateTimeOffset now) =>
        Status == CreditLotStatus.Active && RemainingCredits > 0 && ExpiresAt > now;

    /// <summary>Days a minted refund lot stays usable. Mirrors the default credit-package validity (1 year).</summary>
    private const int RefundValidityDays = 365;

    /// <summary>
    /// Creates a refund lot that expires in <see cref="RefundValidityDays"/> days.
    /// Used when no active lot exists to absorb a refund — the wallet service mints one on the fly.
    /// </summary>
    public static CreditLot CreateRefundLot(int tenantId, int amount, DateTimeOffset now) =>
        Create(
            tenantId,
            amount,
            now,
            now.AddDays(RefundValidityDays),
            CreditSource.Refund,
            new CreditLotSnapshot("Refund", UnitPrice: 0m)
        );
}
