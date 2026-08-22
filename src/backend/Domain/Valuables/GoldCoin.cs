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
/// <para>Per-tenant buy/sell premiums over melt live separately, on the tenant's valuation
/// settings — a coin's weight is a fact, what a given shop pays over melt is a policy.</para>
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

    /// <summary>Fine gold in one piece, in grams. Not a column — derived from the two above.</summary>
    public decimal PureGoldGrams => PureMetal.Grams(GramWeight, Fineness);
}
