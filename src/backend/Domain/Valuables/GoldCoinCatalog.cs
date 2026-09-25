namespace KuyumSmart.Domain.Valuables;

/// <summary>
/// The sarrafiye catalog as code — the source the seeder syncs the <see cref="GoldCoin"/> table to.
/// </summary>
/// <remarks>
/// <para>Weights, finenesses and the has each piece settles at are market conventions rather than shop
/// policy, so they are owned here rather than typed in per tenant. Keeping them in code (and syncing
/// on startup, matched on <see cref="GoldCoin.Code"/>) means a corrected figure actually reaches every
/// existing database instead of only new ones.</para>
///
/// <para>Two series, and Turkish jewelers hold them apart because they weigh differently:
/// <b>ziynet</b> (çeyrek 1.7540 g and its multiples) and <b>cumhuriyet</b> (ata 7.2160 g, plus the
/// gremse and beşibirlik cut from it). Both are 916‰. The Ottoman reşat and hamit share the ata's
/// weight.</para>
///
/// <para><b>Eski and yeni are the same coin at the same weight.</b> They are separate rows because the
/// market quotes them separately — 0.3% to 1.9% apart, varying by coin — and a shop that counts them
/// together settles at the wrong number on every piece. Reşat and hamit take no mintage split: they
/// are Ottoman and the market quotes one price for each.</para>
///
/// <para><b>The has figure is the market's, not the assay's.</b> A çeyrek's metal assays to 1.7540 ×
/// 0.916 = 1.606664 g; the market settles it at 1.605, and a beşibirlik at 33.049 rather than the
/// 33.050 five ata would give. Those are the numbers on every sarrafiye board in the country, so they
/// are the numbers a drawer counts and a fiş settles on. A shop that trades on its own figures
/// overrides them per coin in <see cref="TenantCoinRate"/>.</para>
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

    /// <summary>Has the market settles one çeyrek at. The ziynet series scales off it exactly.</summary>
    private const decimal CeyrekHas = 1.605m;

    /// <summary>Has the market settles one ata at — also reşat and hamit, which weigh the same.</summary>
    private const decimal AtaHas = 6.610m;

    /// <summary>
    /// Display order follows how a jeweler reads the list: smallest piece first, and the two mintages
    /// of one coin adjacent — they are the pair most often confused for each other.
    /// </summary>
    public static IReadOnlyList<GoldCoin> All { get; } =
        [
            Define(CeyrekEski, CeyrekGrams, CeyrekHas, 1),
            Define(CeyrekYeni, CeyrekGrams, CeyrekHas, 2),
            Define(YarimEski, CeyrekGrams * 2, CeyrekHas * 2, 3),
            Define(YarimYeni, CeyrekGrams * 2, CeyrekHas * 2, 4),
            Define(TamEski, CeyrekGrams * 4, CeyrekHas * 4, 5),
            Define(TamYeni, CeyrekGrams * 4, CeyrekHas * 4, 6),
            Define(AtaEski, AtaGrams, AtaHas, 7),
            Define(AtaYeni, AtaGrams, AtaHas, 8),
            Define(Resat, AtaGrams, AtaHas, 9),
            Define(Hamit, AtaGrams, AtaHas, 10),
            Define(GremseEski, AtaGrams * 2.5m, AtaHas * 2.5m, 11),
            Define(GremseYeni, AtaGrams * 2.5m, AtaHas * 2.5m, 12),
            // 33.049 rather than the 33.050 five ata would give. The board says 33.049, and the board
            // is what the shop settles against.
            Define(BesibirlikEski, AtaGrams * 5, 33.049m, 13),
            Define(BesibirlikYeni, AtaGrams * 5, 33.049m, 14),
        ];

    private static GoldCoin Define(string code, decimal gramWeight, decimal pureGoldGrams, int displayOrder) =>
        new()
        {
            Code = code,
            GramWeight = gramWeight,
            Fineness = Karat22,
            PureGoldGrams = pureGoldGrams,
            DisplayOrder = displayOrder,
            IsActive = true,
        };
}
