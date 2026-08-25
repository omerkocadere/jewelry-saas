using KuyumSmart.Domain.ExchangeRates;

namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// A minted gold coin (sarrafiye) the counter trades in — çeyrek, yarım, tam, ata, beşibirlik.
/// </summary>
/// <remarks>
/// <para><b>A seeded catalog table, not an enum.</b> A coin's identity is its weight and fineness,
/// and those are data: a çeyrek ziynet (1.7540 g) and a çeyrek cumhuriyet (1.8040 g) are both 916‰
/// but weigh differently, and shops trade regional variants an enum would have to be recompiled to
/// admit. Same shape as <c>Category</c> — global rather than tenant-scoped, with the display name
/// localized client-side from <c>Code</c>.</para>
///
/// <para>Per-tenant buy/sell margins live separately, on the tenant's valuation settings — a coin's
/// weight is a fact, what a given shop takes over the market is a policy.</para>
/// </remarks>
public class GoldCoin : BaseEntity<int>
{
    /// <summary>Stable identifier — <c>CEYREK</c>, <c>YARIM</c>, <c>TAM</c>, <c>ATA</c>, <c>BESIBIRLIK</c>.</summary>
    /// <remarks>Drives the i18n key (<c>GoldCoin.{Code}.Name</c>), so it must not change once seeded.</remarks>
    public string Code { get; set; } = string.Empty;

    /// <summary>Nominal weight of one piece, in grams.</summary>
    public decimal GramWeight { get; set; }

    /// <summary>Millesimal fineness as a coefficient — 0.916 for the 22K coins Turkey mints.</summary>
    public decimal Fineness { get; set; }

    /// <summary>Order in the tender picker. Lowest first, matching how a jeweler reads the list.</summary>
    public int DisplayOrder { get; set; }

    /// <summary>Retired coins stay for historical rows but drop out of the picker.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The instrument a price provider quotes this coin under, or <c>null</c> when none does.
    /// </summary>
    /// <remarks>
    /// <para><b>Null is ordinary.</b> Reşat and hamit are quoted by no provider, and so is any coin a
    /// shop adds itself. Those price at whatever the seller types — which is the same answer the
    /// counter gets during a provider outage, so it is one path rather than a special case.</para>
    ///
    /// <para>Kept on the coin rather than in a lookup table because it is one fact about one coin, and
    /// every caller that needs the quote is already holding this row.</para>
    /// </remarks>
    public CurrencyCode? RateSymbol { get; set; }

    /// <summary>Fine gold in one piece, in grams. Not a column — derived from the two above.</summary>
    public decimal PureGoldGrams => PureMetal.Grams(GramWeight, Fineness);

    /// <summary>True when this row already says everything <paramref name="spec"/> does.</summary>
    /// <remarks>
    /// The pair to <see cref="ApplySpec"/>, and the two list the same fields on purpose: a seeder that
    /// compares four and copies five re-writes an unchanged row every restart, and one that compares
    /// five and copies four never fixes the one it missed.
    /// </remarks>
    public bool MatchesSpec(GoldCoin spec) =>
        GramWeight == spec.GramWeight
        && Fineness == spec.Fineness
        && DisplayOrder == spec.DisplayOrder
        && RateSymbol == spec.RateSymbol;

    /// <summary>Copies the mint specification onto this row.</summary>
    /// <remarks>
    /// <para><see cref="IsActive"/> is deliberately not among them: a shop that retired a coin it does
    /// not trade should not have it reappear on every restart.</para>
    ///
    /// <para><see cref="RateSymbol"/> <i>is</i>, and has to be — it says which instrument a provider
    /// quotes this coin under. When that changes (a provider starts carrying reşat, or renames a
    /// symbol) every existing database has to learn it, or those shops keep typing prices by hand with
    /// nothing on screen saying why.</para>
    /// </remarks>
    public void ApplySpec(GoldCoin spec)
    {
        GramWeight = spec.GramWeight;
        Fineness = spec.Fineness;
        DisplayOrder = spec.DisplayOrder;
        RateSymbol = spec.RateSymbol;
    }
}
