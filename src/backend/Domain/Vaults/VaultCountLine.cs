using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Vaults;

/// <summary>One valuable on a count sheet: what the book said, and what the person found.</summary>
/// <remarks>
/// <para><b><see cref="CountedQuantity"/> null means "not counted", never "none there".</b> A drawer
/// carries thirty asset rows and a seller at the counter counts the ten that matter; reading the other
/// twenty as zero would write off the whole drawer on the strength of what nobody looked at. A line
/// counted as genuinely empty is an explicit <c>0</c>, and the two are different facts.</para>
///
/// <para><see cref="ExpectedQuantity"/> is frozen when the sheet opens, for the person reading it.
/// It is <i>not</i> what the adjustment is computed against — see
/// <see cref="VaultCount.Settle"/>.</para>
/// </remarks>
public sealed class VaultCountLine : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int VaultCountId { get; }

    // ── The valuable, as columns ──────────────────────────────────────────────
    public ValuableKind Kind { get; private set; }
    public SettlementUnit? Currency { get; private set; }
    public Karat? Purity { get; private set; }
    public int? GoldCoinId { get; private set; }

    /// <summary>The valuable this line counts. Computed from the columns; EF-ignored.</summary>
    public ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>What the drawer's balance said when the sheet opened. Zero for a surplus line.</summary>
    public decimal ExpectedQuantity { get; private set; }

    /// <summary>What the person found. Null until they count this line.</summary>
    public decimal? CountedQuantity { get; private set; }

    /// <summary>
    /// What was actually written into the drawer when the sheet closed, signed. Null on an uncounted
    /// line and on a line that came out even.
    /// </summary>
    /// <remarks>
    /// Recorded rather than recomputed from <see cref="ExpectedQuantity"/>: the drawer can move while
    /// the sheet is open, so the adjustment that was applied is not always the difference the sheet
    /// showed, and only the applied figure reconciles with the drawer's history.
    /// </remarks>
    public decimal? AppliedDifference { get; private set; }

    private VaultCountLine() { }

    public static VaultCountLine Open(ValuableRef asset, decimal expectedQuantity)
    {
        if (!asset.IsValid())
            throw new ArgumentException($"'{asset.AssetKey}' is not a valid valuable reference.", nameof(asset));

        ArgumentOutOfRangeException.ThrowIfNegative(expectedQuantity);

        return new VaultCountLine
        {
            Kind = asset.Kind,
            Currency = asset.Currency,
            Purity = asset.Purity,
            GoldCoinId = asset.GoldCoinId,
            ExpectedQuantity = expectedQuantity,
        };
    }

    /// <param name="counted">
    /// What was found. <c>null</c> clears the line back to uncounted — a seller who typed into the
    /// wrong row needs a way back that is not "type the expected figure", which would silently agree
    /// with the book instead of leaving the line alone.
    /// </param>
    public void Record(decimal? counted)
    {
        if (counted is < 0)
            throw new ArgumentOutOfRangeException(nameof(counted), "A drawer cannot hold less than nothing.");

        CountedQuantity = counted;
    }

    /// <summary>Stamps what the close actually wrote. <c>null</c> for a line that came out even.</summary>
    internal void Settle(decimal? appliedDifference) => AppliedDifference = appliedDifference;
}
