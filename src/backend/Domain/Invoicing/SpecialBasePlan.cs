using System.Globalization;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>A product of the order being invoiced — named in the invoice's note; its money is in the two lines.</summary>
/// <remarks>No personal data: a product and its quantity. The buyer is read live from the channel.</remarks>
public sealed record InvoicedItem
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public required string Name { get; init; }

    public required decimal Quantity { get; init; }

    /// <summary>The products as the invoice's note lists them — "Yüzük × 2, Kolye × 1". Null when there are none.</summary>
    public static string? Describe(IReadOnlyCollection<InvoicedItem> items) =>
        items.Count == 0 ? null : string.Join(", ", items.Select(i => $"{i.Name} × {i.Quantity.ToString("0.##", Turkish)}"));
}

/// <summary>Which of the invoice's two lines.</summary>
public enum InvoiceLineKind
{
    /// <summary>The gold: no VAT on it.</summary>
    Gold = 1,

    /// <summary>The workmanship: VAT on all of it.</summary>
    Labor = 2,
}

/// <summary>One of the invoice's two lines.</summary>
/// <param name="Amount">The line without its VAT — what the invoice prints for it.</param>
public sealed record OrderInvoiceLine(InvoiceLineKind Kind, decimal Amount, decimal VatPercent, decimal Vat)
{
    public string Name => Kind == InvoiceLineKind.Gold ? GoldJewelryTax.GoldLineName : GoldJewelryTax.LaborLineName;

    /// <summary>The line's special base under 805: the workmanship is taxed on all of it, the gold on none of it.</summary>
    public decimal SpecialBase => Kind == InvoiceLineKind.Labor ? Amount : 0m;
}

/// <summary>
/// An order's total split the way the shop invoices it: a share of it is workmanship, VAT included — the special base
/// and the VAT on it — and the rest is the gold, which carries no VAT. One line each.
/// </summary>
/// <remarks>
/// Figured on the order's total, never per product: 20% of a 10.000 TL order is 2.000 TL of workmanship whether it is
/// one bracelet or three rings. Every sum closes — the lines' amounts plus <see cref="Vat"/> are <see cref="Total"/>,
/// what the customer paid.
/// </remarks>
public sealed record SpecialBasePlan(
    decimal Total,
    decimal LaborSharePercent,
    decimal SpecialBase,
    decimal Vat,
    IReadOnlyList<InvoicedItem> Items
)
{
    /// <summary>The workmanship, VAT included: the special base and the VAT on it.</summary>
    public decimal LaborGross => SpecialBase + Vat;

    /// <summary>The gold: what the customer paid less the workmanship.</summary>
    public decimal GoldValue => Total - LaborGross;

    /// <summary>The invoice without its VAT.</summary>
    public decimal TaxExclusive => Total - Vat;

    public IReadOnlyList<OrderInvoiceLine> Lines => LinesOf(Total, SpecialBase, Vat);

    /// <param name="total">What the customer paid, VAT included.</param>
    /// <param name="laborSharePercent">The share of it that is workmanship — above 0 and below 100.</param>
    /// <param name="items">The order's products, for the invoice's note.</param>
    public static Result<SpecialBasePlan> Create(
        decimal total,
        string currencyCode,
        decimal laborSharePercent,
        IReadOnlyList<InvoicedItem> items
    )
    {
        // The share is a setting its validator keeps inside (0, 100): outside it is a bug, not an order to refuse.
        if (laborSharePercent is <= 0m or >= 100m)
            throw new ArgumentOutOfRangeException(nameof(laborSharePercent), laborSharePercent, "Must be above 0 and below 100.");

        if (!string.Equals(currencyCode, "TRY", StringComparison.OrdinalIgnoreCase))
            return Result.Failure<SpecialBasePlan>(InvoicingErrors.UnsupportedCurrency(currencyCode));

        total = ValuationMath.RoundMoney(total);
        if (total <= 0m)
            return Result.Failure<SpecialBasePlan>(InvoicingErrors.NothingToInvoice);

        var laborGross = ValuationMath.RoundMoney(total * laborSharePercent / 100m);
        var specialBase = ValuationMath.RoundMoney(laborGross / (1m + GoldJewelryTax.VatPercent / 100m));

        return new SpecialBasePlan(total, laborSharePercent, specialBase, laborGross - specialBase, items);
    }

    /// <summary>
    /// An invoice's lines from its figures: the gold, then the workmanship. A line too small to round to a kuruş — the
    /// workmanship of a few kuruş' order — is left off rather than printed as nothing.
    /// </summary>
    public static IReadOnlyList<OrderInvoiceLine> LinesOf(decimal total, decimal specialBase, decimal vat) =>
        [
            .. new[]
            {
                new OrderInvoiceLine(InvoiceLineKind.Gold, total - specialBase - vat, 0m, 0m),
                new OrderInvoiceLine(InvoiceLineKind.Labor, specialBase, GoldJewelryTax.VatPercent, vat),
            }.Where(line => line.Amount > 0m),
        ];
}
