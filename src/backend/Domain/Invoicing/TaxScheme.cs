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

    /// <summary>
    /// Gold sold online, the way the tenant's accountant has it invoiced: the metal exempt under 230 (md. 17/4-g) and
    /// the workmanship taxed — invoice type <c>ISTISNA</c>, both lines named for the product.
    /// </summary>
    GoldExempt = 4,
}

/// <summary>The type an e-invoice declares (<i>fatura tipi</i>) — GİB's own, of which a tenant's sales fall under three.</summary>
/// <remarks>
/// Decided by the <see cref="TaxScheme"/> (<see cref="TaxSchemes.InvoiceTypeOf"/>). Whoever writes an invoice out — the
/// PayFlex request, the demo's PDF — turns it into its own code or wording, and none of them decides it again.
/// </remarks>
public enum InvoiceType
{
    /// <summary><c>SATIS</c>: a sale taxed on all of it.</summary>
    Sale = 1,

    /// <summary><c>ISTISNA</c>: part of it exempt, under an exemption code.</summary>
    Exemption = 2,

    /// <summary><c>OZELMATRAH</c>: taxed on a special base, under a special-base code.</summary>
    SpecialBase = 3,
}

/// <summary>What the law fixes about each <see cref="TaxScheme"/>, and the rates a tenant may pick between.</summary>
/// <remarks>
/// <para>KDV Kanunu md. 23: on gold and silver jewelry and coins the VAT base is the price less the bullion in it — a
/// special base (<i>özel matrah</i>). On an e-invoice that is invoice type <c>OZELMATRAH</c> with a special-base code
/// (GİB UBL-TR Kod Listeleri v1.26): 805 for gold, 808 for silver.</para>
/// <para><b>Two lines, the tenant's rule made visible:</b> the metal at 0% with no special base, and the workmanship at
/// its rate on its whole amount, its special base under the code — so the invoice stays <c>OZELMATRAH</c> and a reader
/// sees which part is metal and which is workmanship. Not a normal sale with a 351 metal line: that is the form for VAT
/// outside the return's codes, and 805 / 808 exist for exactly this.</para>
/// <para><b>Gold bars are invoiced as coins are</b> — the owner's rule (2026-10-03), under 805 with the tenant's share.</para>
/// <para><b>An online order's gold is the other reading</b>: the same two lines and the same figures, but the metal is
/// exempt under 230 (md. 17/4-g) on an <c>ISTISNA</c> invoice rather than outside a special base — the form the
/// tenant's accountant issues (a sample invoice, 2026-10-06). 230 names bullion and precious stones, not worked
/// jewelry: the tenant's accountant owns that reading, and the counter's fişler stay under 805.</para>
/// <para>The rates are the law's, not a tenant setting: 18% became 20% in 2023 by decree. The one who issues an invoice
/// may pick another of them for it — a piece taxed at a reduced rate — never a figure of their own.</para>
/// </remarks>
public static class TaxSchemes
{
    /// <summary>The rate an invoice starts from, as a percentage.</summary>
    public const decimal DefaultVatPercent = 20m;

    /// <summary>What an online order's invoice calls what was sold, until the tenant says otherwise.</summary>
    public const string DefaultOnlineItemName = "Kişiselleştirilebilir takı";

    /// <summary>What the workmanship line is called on the invoice.</summary>
    public const string LaborLineName = "İşçilik";

    /// <summary>
    /// The VAT rates an invoice may carry. Nothing at 0%: an invoice with no VAT at all needs an exemption reason and a
    /// type of its own (<c>ISTISNA</c>), which is not one of these schemes.
    /// </summary>
    public static IReadOnlyList<decimal> AllowedVatPercents { get; } = [1m, 10m, 20m];

    /// <summary>The price is split into its metal and its workmanship, and the metal carries no VAT — under a special base or exempt.</summary>
    public static bool SplitsMetal(this TaxScheme scheme) =>
        scheme is TaxScheme.GoldSpecialBase or TaxScheme.SilverSpecialBase or TaxScheme.GoldExempt;

    /// <summary>
    /// The type of invoice the scheme makes: a special-base one for gold and silver, an exemption for an online order's
    /// gold, a sale for anything else.
    /// </summary>
    public static InvoiceType InvoiceTypeOf(this TaxScheme scheme) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase or TaxScheme.SilverSpecialBase => InvoiceType.SpecialBase,
            TaxScheme.GoldExempt => InvoiceType.Exemption,
            _ => InvoiceType.Sale,
        };

    /// <summary>An <c>OZELMATRAH</c> invoice: the metal is outside a special base, rather than exempt.</summary>
    public static bool IsSpecialBase(this TaxScheme scheme) => scheme.InvoiceTypeOf() == InvoiceType.SpecialBase;

    /// <summary>GİB's code for the scheme — a special-base code (805, 808) or an exemption code (230); none for a standard sale.</summary>
    public static string? ReasonCode(this TaxScheme scheme) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase => "805",
            TaxScheme.SilverSpecialBase => "808",
            TaxScheme.GoldExempt => "230",
            _ => null,
        };

    /// <summary>GİB's own wording for <see cref="ReasonCode"/>, printed beside it on the invoice.</summary>
    public static string? ReasonText(this TaxScheme scheme) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase =>
                "Altından Mamül veya Altın İçeren Ziynet Eşyaları İle Sikke Altınların Teslimi",
            TaxScheme.SilverSpecialBase => "Külçe Gümüş ve Gümüşten Mamül Eşya Teslimleri",
            TaxScheme.GoldExempt => "17/4-g Külçe Altın, Külçe Gümüş Ve Kiymetli Taşlarin Teslimi",
            _ => null,
        };

    /// <summary>
    /// The line of an invoice that carries the scheme's code: the workmanship under a special base, which is what the code
    /// is the base of — the metal under an exemption, which is what it exempts.
    /// </summary>
    public static bool CarriesReason(this TaxScheme scheme, InvoiceLineKind line) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase or TaxScheme.SilverSpecialBase => line == InvoiceLineKind.Labor,
            TaxScheme.GoldExempt => line == InvoiceLineKind.Gold,
            _ => false,
        };

    /// <summary>
    /// The invoice's tax total has a subtotal per rate, and PayFlex refuses a 0% one without a reason. A special-base
    /// invoice codes every subtotal, as it was taken by the test service; an exempt one codes the exempt rate only.
    /// </summary>
    public static bool CodesSubtotal(this TaxScheme scheme, decimal vatPercent) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase or TaxScheme.SilverSpecialBase => true,
            TaxScheme.GoldExempt => vatPercent == 0m,
            _ => false,
        };

    /// <summary>The metal line of a split invoice: which metal.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A standard sale has no metal line.</exception>
    public static InvoiceLineKind MetalKind(this TaxScheme scheme) =>
        scheme switch
        {
            TaxScheme.GoldSpecialBase or TaxScheme.GoldExempt => InvoiceLineKind.Gold,
            TaxScheme.SilverSpecialBase => InvoiceLineKind.Silver,
            _ => throw new ArgumentOutOfRangeException(
                nameof(scheme),
                scheme,
                "Only a split invoice has a metal line."
            ),
        };

    /// <summary>
    /// What the metal and the workmanship lines are called. A special-base invoice names the metal and says the rest is
    /// workmanship; an exempt one names the product on both, as the tenant's accountant issues it.
    /// </summary>
    /// <param name="productName">What the exempt invoice calls what was sold. Not used by a special-base one.</param>
    /// <exception cref="ArgumentOutOfRangeException">A standard sale has no such lines.</exception>
    public static (string Metal, string Labor) LineNames(this TaxScheme scheme, string? productName)
    {
        if (scheme != TaxScheme.GoldExempt)
        {
            return scheme switch
            {
                TaxScheme.GoldSpecialBase => ("Altın", LaborLineName),
                TaxScheme.SilverSpecialBase => ("Gümüş", LaborLineName),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(scheme),
                    scheme,
                    "Only a split invoice has a metal line."
                ),
            };
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        return (productName, $"{productName} işçiliği");
    }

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
