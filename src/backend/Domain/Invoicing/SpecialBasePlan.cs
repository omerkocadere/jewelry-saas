using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>
/// A sale's total split the way the shop invoices gold and silver: a share of it is workmanship, VAT included — the
/// special base and the VAT on it — and the rest is the metal, which carries no VAT. One line each.
/// </summary>
/// <remarks>
/// Figured on the sale's total, never per product: 20% of a 10.000 TL sale is 2.000 TL of workmanship whether it is
/// one bracelet or three rings. Every sum closes — the lines' amounts plus <see cref="InvoicePlan.Vat"/> are
/// <see cref="InvoicePlan.Total"/>, what the customer paid.
/// </remarks>
/// <param name="LaborSharePercent">The share of the total that is workmanship.</param>
/// <param name="SpecialBase">The workmanship without its VAT — what the VAT is charged on.</param>
public sealed record SpecialBasePlan(
    TaxScheme Scheme,
    decimal Total,
    decimal LaborSharePercent,
    decimal VatPercent,
    decimal SpecialBase,
    decimal Vat,
    IReadOnlyList<InvoicedItem> Items
) : InvoicePlan(Scheme, Total, VatPercent, Vat, Items)
{
    /// <summary>The workmanship, VAT included: the special base and the VAT on it.</summary>
    public decimal LaborGross => SpecialBase + Vat;

    /// <summary>
    /// The metal, then the workmanship. A line too small to round to a kuruş — the workmanship of a few kuruş' sale — is
    /// left off rather than printed as nothing.
    /// </summary>
    public override IReadOnlyList<InvoiceLine> Lines
    {
        get
        {
            var (metalKind, metalName) = Scheme.MetalLine();
            return
            [
                .. new[]
                {
                    new InvoiceLine(metalKind, metalName, Total - SpecialBase - Vat, 0m, 0m),
                    new InvoiceLine(InvoiceLineKind.Labor, TaxSchemes.LaborLineName, SpecialBase, VatPercent, Vat),
                }.Where(line => line.Amount > 0m),
            ];
        }
    }

    /// <param name="scheme">Gold or silver — <see cref="TaxScheme.Standard"/> has no special base.</param>
    /// <param name="total">What the customer paid, VAT included.</param>
    /// <param name="laborSharePercent">The share of it that is workmanship — above 0 and below 100.</param>
    /// <param name="vatPercent">The rate the workmanship carries — one of <see cref="TaxSchemes.AllowedVatPercents"/>.</param>
    /// <param name="items">What was sold, for the invoice's note.</param>
    public static Result<SpecialBasePlan> Create(
        TaxScheme scheme,
        decimal total,
        string currencyCode,
        decimal laborSharePercent,
        decimal vatPercent,
        IReadOnlyList<InvoicedItem> items
    )
    {
        if (!scheme.IsSpecialBase())
            throw new ArgumentException($"{scheme} has no special base to split a total by.", nameof(scheme));

        // The share is a figure its validator keeps inside (0, 100): outside it is a bug, not a sale to refuse.
        if (laborSharePercent is <= 0m or >= 100m)
            throw new ArgumentOutOfRangeException(nameof(laborSharePercent), laborSharePercent, "Must be above 0 and below 100.");

        TaxSchemes.EnsureAllowed(vatPercent);

        if (EnsureLira(currencyCode) is { IsFailure: true } notLira)
            return Result.Failure<SpecialBasePlan>(notLira.Error);

        total = ValuationMath.RoundMoney(total);
        if (total <= 0m)
            return Result.Failure<SpecialBasePlan>(InvoicingErrors.NothingToInvoice);

        var laborGross = ValuationMath.RoundMoney(total * laborSharePercent / 100m);
        var specialBase = ValuationMath.RoundMoney(laborGross / (1m + vatPercent / 100m));

        return new SpecialBasePlan(scheme, total, laborSharePercent, vatPercent, specialBase, laborGross - specialBase, items);
    }
}
