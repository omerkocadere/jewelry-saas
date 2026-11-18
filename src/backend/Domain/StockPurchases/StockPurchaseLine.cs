using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.StockPurchases;

/// <summary>
/// One line of a stock purchase: so many grams at one hallmark, bought at one labour rate.
/// </summary>
/// <remarks>
/// <para><b>A weight, not pieces.</b> "1.200 gram 14 ayar, 40 milyem işçilik" is the whole of what a
/// workshop hands over and the whole of what is agreed; the pieces inside are barcoded later, one by
/// one, out of the drawer this line fills. <see cref="PieceCount"/> is a note for the count sheet and
/// nothing is computed from it.</para>
///
/// <para><b>Labour is a rate per gram, in the unit it was agreed in.</b> Quoted in milyem it is fine
/// gold — 40 milyem is 0,040 g of has for every gram — and the tenant owes it as has, on top of the
/// metal. Quoted in money it is dollars or lira a gram, and the tenant owes it as that money. Neither is
/// converted into the other here: a rate would be needed, and the debt is whatever the two of them
/// said. <see cref="LabourUnit"/> is therefore the register the labour is owed in, which is exactly
/// what <see cref="SettlementUnit"/> names.</para>
///
/// <para><b>Both figures are worked out once, on the line.</b> <see cref="FineGrams"/> and
/// <see cref="LabourAmount"/> are what the supplier's account is debited with; stored, so a purchase
/// from March still reads what was owed for it after a hallmark's fineness is ever revisited.</para>
/// </remarks>
public sealed class StockPurchaseLine : BaseEntity<int>, ITenantEntity
{
    /// <summary>The most labour a line may carry in milyem — the same bound a product's işçilik has.</summary>
    public const decimal MaxFineLabourRate = 0.999m;

    /// <summary>The tenant of the purchase it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

    public int StockPurchaseId { get; }

    /// <summary>The hallmark the goods are stamped with. A gold karat.</summary>
    public Karat Purity { get; private set; }

    /// <summary>What the scale read, in grams.</summary>
    public decimal Grams { get; private set; }

    /// <summary>How many pieces the weight is made of, when anyone counted. Informational.</summary>
    public int? PieceCount { get; private set; }

    /// <summary>
    /// Labour for one gram, in <see cref="LabourUnit"/> — 0,040 for 40 milyem, 3 for three dollars a
    /// gram. Zero for goods bought without labour.
    /// </summary>
    public decimal LabourRate { get; private set; }

    /// <summary>
    /// The register the labour is owed in: <see cref="SettlementUnit.PureGoldGram"/> when it was quoted
    /// in milyem, a currency when it was quoted in money.
    /// </summary>
    public SettlementUnit LabourUnit { get; private set; }

    /// <summary>The fine gold in the goods themselves: grams × the hallmark's fineness.</summary>
    public decimal FineGrams { get; private set; }

    /// <summary>
    /// The labour the whole line came to, in <see cref="LabourUnit"/>: grams × <see cref="LabourRate"/>.
    /// </summary>
    public decimal LabourAmount { get; private set; }

    public string? Description { get; private set; }

    /// <summary>The valuable this line puts into the drawer. Computed from the hallmark; EF-ignored.</summary>
    public ValuableRef Asset => ValuableRef.GoldJewelry(Purity);

    private StockPurchaseLine() { }

    /// <exception cref="ArgumentException">
    /// A hallmark that is not gold, or labour in a unit a purchase cannot owe — fine silver, or a money
    /// nothing can value. The validator answers both with a field error long before this.
    /// </exception>
    public static StockPurchaseLine Create(
        Karat purity,
        decimal grams,
        decimal labourRate,
        SettlementUnit labourUnit,
        int? pieceCount = null,
        string? description = null
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(grams);
        ArgumentOutOfRangeException.ThrowIfNegative(labourRate);

        if (!KaratFineness.AlloyedGoldKarats.Contains(purity))
            throw new ArgumentException($"{purity} is not a hallmark jewellery is made at.", nameof(purity));

        if (!IsLabourUnit(labourUnit))
            throw new ArgumentException($"Labour cannot be owed in {labourUnit}.", nameof(labourUnit));

        if (labourUnit.IsMetal())
            ArgumentOutOfRangeException.ThrowIfGreaterThan(labourRate, MaxFineLabourRate);

        return new StockPurchaseLine
        {
            Purity = purity,
            Grams = grams,
            PieceCount = pieceCount,
            LabourRate = labourRate,
            LabourUnit = labourUnit,
            FineGrams = ValuationMath.RoundFineGrams(PureMetal.Grams(purity, grams)),
            // Rounded on the product, in the labour's own precision: has to the milligram, money to
            // the kuruş.
            LabourAmount = labourUnit.IsMetal()
                ? ValuationMath.RoundFineGrams(grams * labourRate)
                : ValuationMath.RoundMoney(grams * labourRate),
            Description = description,
        };
    }

    /// <summary>
    /// Whether labour may be quoted in <paramref name="unit"/>: milyem of fine gold, or a money the
    /// tenant prices in.
    /// </summary>
    /// <remarks>
    /// Fine silver is out because the goods are gold; sterling because nothing here quotes it — the
    /// same line <see cref="SettlementUnitExtensions.CanBeValuedInHas"/> draws for a drawer.
    /// </remarks>
    public static bool IsLabourUnit(SettlementUnit unit) =>
        unit is SettlementUnit.PureGoldGram || (unit.IsCurrency() && unit.CanBeValuedInHas());
}
