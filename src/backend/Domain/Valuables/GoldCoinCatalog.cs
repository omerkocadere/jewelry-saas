namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The sarrafiye catalog as code — the source the seeder syncs the <see cref="GoldCoin"/> table to.
/// </summary>
/// <remarks>
/// <para>Weights and finenesses are mint specifications, not shop policy, so they are owned here
/// rather than typed in per tenant. Keeping them in code (and syncing on startup, matched on
/// <see cref="GoldCoin.Code"/>) means a corrected weight actually reaches every existing database
/// instead of only new ones.</para>
///
/// <para>Two series, and Turkish jewelers hold them apart because they weigh differently:
/// <b>ziynet</b> (çeyrek 1.7540 g and its multiples) and <b>cumhuriyet</b> (ata 7.2160 g, plus the
/// gremse and beşibirlik cut from it). Both are 916‰. The Ottoman reşat and hamit share the ata's
/// weight.</para>
///
/// <para><b>Eski and yeni are the same coin at the same weight.</b> They are separate rows because
/// the market prices them separately — 0.3% to 1.9% apart, varying by coin — and a shop that counts
/// them together settles at the wrong number. The difference is entirely a premium, and
/// <c>TenantCoinPremium</c> is keyed by coin id, so one row per mintage is what lets the existing
/// model carry it with no new concept. Reşat and hamit take no mintage: they are Ottoman, the market
/// quotes one price for each, and a split nobody trades is two rows to pick wrongly between.</para>
///
/// <para>Nominal specifications carry four decimals. The <c>(9,2)</c> gram rule in the backend guide
/// is about scale readings; a mint's specification is not one.</para>
/// </remarks>
public static class GoldCoinCatalog
{
    // Ziynet series — çeyrek and its multiples.
    public const string CeyrekEski = "CEYREK_ESKI";
    public const string CeyrekYeni = "CEYREK_YENI";
    public const string YarimEski = "YARIM_ESKI";
    public const string YarimYeni = "YARIM_YENI";
    public const string TamEski = "TAM_ESKI";
    public const string TamYeni = "TAM_YENI";

    // Cumhuriyet series — ata and the pieces cut from it.
    public const string AtaEski = "ATA_ESKI";
    public const string AtaYeni = "ATA_YENI";
    public const string GremseEski = "GREMSE_ESKI";
    public const string GremseYeni = "GREMSE_YENI";
    public const string BesibirlikEski = "BESIBIRLIK_ESKI";
    public const string BesibirlikYeni = "BESIBIRLIK_YENI";

    // Ottoman — no mintage split; the market quotes one price for each.
    public const string Resat = "RESAT";
    public const string Hamit = "HAMIT";

    /// <summary>Millesimal fineness of every Turkish-minted coin below.</summary>
    private const decimal Karat22 = 0.916m;

    /// <summary>Ziynet quarter. The whole ziynet series is a multiple of this.</summary>
    private const decimal CeyrekGrams = 1.7540m;

    /// <summary>Cumhuriyet full coin. The gremse and beşibirlik are cut from this.</summary>
    private const decimal AtaGrams = 7.2160m;

    /// <summary>
    /// Codes this catalog has replaced.
    /// </summary>
    /// <remarks>
    /// <para>The mintage-less originals, superseded when eski and yeni became separate rows. Left in
    /// the database because drawer balances and movements point at them, but deactivated so no new
    /// row can be booked against a coin whose price nobody quotes.</para>
    ///
    /// <para>Distinct from a shop retiring a coin it does not trade — that is
    /// <see cref="GoldCoin.IsActive"/> set by the shop, which the seeder never overwrites. This list
    /// is the catalog superseding its own code, which is a fact about the catalog and does get
    /// applied.</para>
    /// </remarks>
    public static IReadOnlyList<string> Superseded { get; } =
        ["CEYREK", "YARIM", "TAM", "ATA", "GREMSE", "BESIBIRLIK"];

    /// <summary>
    /// Display order follows how a jeweler reads the list: smallest piece first, and the two mintages
    /// of one coin adjacent — they are the pair most often confused for each other.
    /// </summary>
    public static IReadOnlyList<GoldCoin> All { get; } =
        [
            Define(CeyrekEski, CeyrekGrams, 1),
            Define(CeyrekYeni, CeyrekGrams, 2),
            Define(YarimEski, CeyrekGrams * 2, 3),
            Define(YarimYeni, CeyrekGrams * 2, 4),
            Define(TamEski, CeyrekGrams * 4, 5),
            Define(TamYeni, CeyrekGrams * 4, 6),
            Define(AtaEski, AtaGrams, 7),
            Define(AtaYeni, AtaGrams, 8),
            Define(Resat, AtaGrams, 9),
            Define(Hamit, AtaGrams, 10),
            Define(GremseEski, AtaGrams * 2.5m, 11),
            Define(GremseYeni, AtaGrams * 2.5m, 12),
            Define(BesibirlikEski, AtaGrams * 5, 13),
            Define(BesibirlikYeni, AtaGrams * 5, 14),
        ];

    private static GoldCoin Define(string code, decimal gramWeight, int displayOrder) =>
        new()
        {
            Code = code,
            GramWeight = gramWeight,
            Fineness = Karat22,
            DisplayOrder = displayOrder,
            IsActive = true,
        };
}
