namespace KuyumSmart.Domain.Invoicing;

/// <summary>How the law taxes a piece of gold jewelry: VAT on the workmanship only, the gold itself carrying none.</summary>
/// <remarks>
/// <para>KDV Kanunu md. 23: on gold jewelry and coins the VAT base is the price less the bullion gold in it — a
/// special base (<i>özel matrah</i>). On an e-invoice that is invoice type <c>OZELMATRAH</c> with special-base code
/// <see cref="SpecialBaseCode"/> (GİB UBL-TR Kod Listeleri v1.26).</para>
/// <para><b>Two lines, the shop's rule made visible:</b> <see cref="GoldLineName"/> at 0% and no special base, and
/// <see cref="LaborLineName"/> at <see cref="VatPercent"/>% on its whole amount, its special base under 805 — so the
/// invoice stays <c>OZELMATRAH</c> and a reader sees which part is gold and which is workmanship. Not a normal sale with
/// a 351 gold line: that is the form for VAT outside the return's codes, and 805 exists for exactly this.</para>
/// <para>Not a shop setting. The rate is the law's too: 18% became 20% in 2023 by decree, a deploy rather than a
/// choice a shop makes.</para>
/// </remarks>
public static class GoldJewelryTax
{
    /// <summary>GİB special-base code: gold jewelry and gold coins.</summary>
    public const string SpecialBaseCode = "805";

    /// <summary>GİB's own wording for <see cref="SpecialBaseCode"/>, printed beside it on the invoice.</summary>
    public const string SpecialBaseReason = "Altından Mamül veya Altın İçeren Ziynet Eşyaları İle Sikke Altınların Teslimi";

    /// <summary>VAT on the workmanship, as a percentage.</summary>
    public const decimal VatPercent = 20m;

    /// <summary>What the gold line is called on the invoice.</summary>
    public const string GoldLineName = "Altın";

    /// <summary>What the workmanship line is called on the invoice.</summary>
    public const string LaborLineName = "İşçilik";
}
