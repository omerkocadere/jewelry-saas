namespace KuyumSmart.Domain.Invoicing;

/// <summary>How an invoice is taxed — which decides its type, its lines and the code it carries.</summary>
/// <remarks>The numbers are stored on the invoice, so they are never reused or renumbered.</remarks>
public enum TaxScheme
{
    /// <summary>Gold jewelry, coins and bars: VAT on the workmanship only, the gold itself carrying none — special base 805.</summary>
    GoldSpecialBase = 1,

    /// <summary>Silver: the same split, under special base 808.</summary>
    SilverSpecialBase = 2,

    /// <summary>A piece with no bullion to take out of its price — a watch, an accessory: VAT on all of it, a line per piece.</summary>
    Standard = 3,
}

/// <summary>What the law fixes about each <see cref="TaxScheme"/>, and the rates a shop may pick between.</summary>
/// <remarks>
/// <para>KDV Kanunu md. 23: on gold and silver jewelry and coins the VAT base is the price less the bullion in it — a
/// special base (<i>özel matrah</i>). On an e-invoice that is invoice type <c>OZELMATRAH</c> with a special-base code
/// (GİB UBL-TR Kod Listeleri v1.26): 805 for gold, 808 for silver.</para>
/// <para><b>Two lines, the shop's rule made visible:</b> the metal at 0% with no special base, and the workmanship at
/// its rate on its whole amount, its special base under the code — so the invoice stays <c>OZELMATRAH</c> and a reader
/// sees which part is metal and which is workmanship. Not a normal sale with a 351 metal line: that is the form for VAT
/// outside the return's codes, and 805 / 808 exist for exactly this.</para>
/// <para><b>Gold bars are invoiced as coins are</b> — the owner's rule (2026-10-03), under 805 with the shop's share.
/// The exemption for bullion (230, md. 17/4-g) is the other reading, and the accountant's to ask for.</para>
/// <para>The rates are the law's, not a shop setting: 18% became 20% in 2023 by decree. The one who issues an invoice
/// may pick another of them for it — a piece taxed at a reduced rate — never a figure of their own.</para>
/// </remarks>
public static class TaxSchemes
{
    /// <summary>The rate an invoice starts from, as a percentage.</summary>
    public const decimal DefaultVatPercent = 20m;

    /// <summary>What the workmanship line is called on the invoice.</summary>
    public const string LaborLineName = "İşçilik";

    /// <summary>
    /// The VAT rates an invoice may carry. Nothing at 0%: an invoice with no VAT at all needs an exemption reason and a
    /// type of its own (<c>ISTISNA</c>), which is not one of these schemes.
    /// </summary>
    public static IReadOnlyList<decimal> AllowedVatPercents { get; } = [1m, 10m, 20m];

    /// <summary>The price is split into its metal and its workmanship, and only the workmanship is taxed.</summary>
    public static bool IsSpecialBase(this TaxScheme scheme) => scheme is TaxScheme.GoldSpecialBase or TaxScheme.SilverSpecialBase;

    /// <summary>GİB's special-base code for the scheme — none for a standard sale.</summary>
    public static string? SpecialBaseCode(this TaxScheme scheme) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase => "805",
            TaxScheme.SilverSpecialBase => "808",
            _ => null,
        };

    /// <summary>GİB's own wording for <see cref="SpecialBaseCode"/>, printed beside it on the invoice.</summary>
    public static string? SpecialBaseReason(this TaxScheme scheme) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase => "Altından Mamül veya Altın İçeren Ziynet Eşyaları İle Sikke Altınların Teslimi",
            TaxScheme.SilverSpecialBase => "Külçe Gümüş ve Gümüşten Mamül Eşya Teslimleri",
            _ => null,
        };

    /// <summary>The metal line of a special-base invoice: which metal, and what the invoice calls it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A standard sale has no metal line.</exception>
    public static (InvoiceLineKind Kind, string Name) MetalLine(this TaxScheme scheme) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase => (InvoiceLineKind.Gold, "Altın"),
            TaxScheme.SilverSpecialBase => (InvoiceLineKind.Silver, "Gümüş"),
            _ => throw new ArgumentOutOfRangeException(nameof(scheme), scheme, "Only a special-base invoice has a metal line."),
        };

    /// <summary>Refuses a rate that is not one of <see cref="AllowedVatPercents"/>.</summary>
    /// <remarks>The validators keep a request inside the list: a rate outside it here is a bug, not an invoice to refuse.</remarks>
    public static void EnsureAllowed(decimal vatPercent)
    {
        if (!AllowedVatPercents.Contains(vatPercent))
        {
            throw new ArgumentOutOfRangeException(
                nameof(vatPercent),
                vatPercent,
                $"Must be one of {string.Join(", ", AllowedVatPercents)}."
            );
        }
    }
}
