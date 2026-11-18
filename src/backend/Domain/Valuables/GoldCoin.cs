namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// A minted gold coin (sarrafiye) the counter trades in — çeyrek, yarım, tam, ata, beşibirlik.
/// </summary>
/// <remarks>
/// <para><b>A seeded catalog table, not an enum.</b> A coin's identity is its weight and fineness,
/// and those are data: a çeyrek ziynet (1.7540 g) and a çeyrek cumhuriyet (1.8040 g) are both 916‰
/// but weigh differently, and tenants trade regional variants an enum would have to be recompiled to
/// admit. Same shape as <c>Category</c> — global rather than tenant-scoped, with the display name
/// localized client-side from <c>Code</c>.</para>
///
/// <para>Per-tenant has multipliers live separately, on <see cref="TenantCoinRate"/> — how much has a
/// tenant books, pays and charges for a piece is policy, and the figures here are only the market
/// convention it starts from.</para>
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
    /// Has grams one piece counts for — the figure the market trades this coin on.
    /// </summary>
    /// <remarks>
    /// <para><b>Stored, and deliberately not <see cref="GramWeight"/> × <see cref="Fineness"/>.</b>
    /// That product is what the metal in the piece assays to (1.606664 g for a çeyrek); the market
    /// settles a çeyrek at 1.605, and every jeweler in the country quotes, counts and settles on the
    /// market's figure. Deriving it put the drawer a milyem and a half off the number the tenant's own
    /// sarrafiye sheet says, on every coin it holds.</para>
    ///
    /// <para>This is the catalog convention only. A tenant that trades on its own figures overrides all
    /// three sides in <see cref="TenantCoinRate"/>, and a missing row means exactly this value.</para>
    /// </remarks>
    public decimal PureGoldGrams { get; set; }

    /// <summary>True when this row already says everything <paramref name="spec"/> does.</summary>
    /// <remarks>
    /// The pair to <see cref="ApplySpec"/>, and the two list the same fields on purpose: a seeder that
    /// compares three and copies four re-writes an unchanged row every restart, and one that compares
    /// four and copies three never fixes the one it missed.
    /// </remarks>
    public bool MatchesSpec(GoldCoin spec) =>
        GramWeight == spec.GramWeight
        && Fineness == spec.Fineness
        && PureGoldGrams == spec.PureGoldGrams
        && DisplayOrder == spec.DisplayOrder;

    /// <summary>Copies the mint specification onto this row.</summary>
    /// <remarks>
    /// <para><see cref="IsActive"/> is deliberately not among them: a tenant that retired a coin it does
    /// not trade should not have it reappear on every restart.</para>
    ///
    /// <para><see cref="PureGoldGrams"/> <i>is</i>, and has to be — it is the market's settlement
    /// figure for the piece, and a correction to it has to reach databases that already hold the row
    /// or those tenants keep booking coins at a has weight the market stopped using. A tenant that has
    /// set its own multipliers is untouched: those live on <see cref="TenantCoinRate"/>.</para>
    /// </remarks>
    public void ApplySpec(GoldCoin spec)
    {
        GramWeight = spec.GramWeight;
        Fineness = spec.Fineness;
        PureGoldGrams = spec.PureGoldGrams;
        DisplayOrder = spec.DisplayOrder;
    }
}
