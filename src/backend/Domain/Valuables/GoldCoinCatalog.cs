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
/// <para>Nominal specifications carry four decimals. The <c>(9,2)</c> gram rule in the backend guide
/// is about scale readings; a mint's specification is not one.</para>
///
/// <para><b>Open with the customer:</b> shops that trade the quarter and half of the <i>cumhuriyet</i>
/// series (1.8040 g / 3.6080 g, "eski çeyrek") alongside the ziynet ones need those as extra rows.
/// Adding them is a catalog entry, which is exactly why this is a table and not an enum.</para>
/// </remarks>
public static class GoldCoinCatalog
{
    public const string Ceyrek = "CEYREK";
    public const string Yarim = "YARIM";
    public const string Tam = "TAM";
    public const string Ata = "ATA";
    public const string Gremse = "GREMSE";
    public const string Besibirlik = "BESIBIRLIK";
    public const string Resat = "RESAT";
    public const string Hamit = "HAMIT";

    /// <summary>Millesimal fineness of every Turkish-minted coin below.</summary>
    private const decimal Karat22 = 0.916m;

    /// <summary>Ziynet quarter. The whole ziynet series is a multiple of this.</summary>
    private const decimal CeyrekGrams = 1.7540m;

    /// <summary>Cumhuriyet full coin. The gremse and beşibirlik are cut from this.</summary>
    private const decimal AtaGrams = 7.2160m;

    /// <summary>Display order follows how a jeweler reads the list: smallest piece first.</summary>
    public static IReadOnlyList<GoldCoin> All { get; } =
        [
            Define(Ceyrek, CeyrekGrams, 1),
            Define(Yarim, CeyrekGrams * 2, 2),
            Define(Tam, CeyrekGrams * 4, 3),
            Define(Ata, AtaGrams, 4),
            Define(Resat, AtaGrams, 5),
            Define(Hamit, AtaGrams, 6),
            Define(Gremse, AtaGrams * 2.5m, 7),
            Define(Besibirlik, AtaGrams * 5, 8),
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
