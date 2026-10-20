using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>
/// A sale's total split the way the shop invoices gold and silver: a share of it is workmanship, VAT included — the
/// special base and the VAT on it — and the rest is the metal, which carries no VAT. One line each.
/// </summary>
/// <remarks>
/// <para>Under <see cref="TaxScheme.GoldExempt"/> the figures are the same and only what is printed differs, so it is
/// this plan too: <see cref="InvoicePlan.Items"/> then holds the one product name both lines are called after.</para>
/// Figured on the sale's total, never per product: 20% of a 10.000 TL sale is 2.000 TL of workmanship whether it is
/// one bracelet or three rings. Every sum closes — the lines' amounts plus <see cref="InvoicePlan.Vat"/> are
/// <see cref="InvoicePlan.Total"/>, what the customer paid.</para>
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
    /// The metal, then the workmanship. A line too small to round to a kuruş — the workmanship of a few kuruş' sale, or
    /// an exempt invoice issued at a share of 0 — is left off rather than printed as nothing.
    /// </summary>
    public override IReadOnlyList<InvoiceLine> Lines
    {
        get
        {
            var (metalName, laborName) = Scheme.LineNames(Items.FirstOrDefault()?.Name);
            var metal = Total - SpecialBase - Vat;

            return
            [
                .. new[]
                {
                    // Outside a special base, the metal has no base at all; exempt (230), its base is what is exempted.
                    new InvoiceLine(Scheme.MetalKind(), metalName, metal, 0m, 0m, Scheme.IsSpecialBase() ? 0m : metal),
                    new InvoiceLine(InvoiceLineKind.Labor, laborName, SpecialBase, VatPercent, Vat, SpecialBase),
                }.Where(line => line.Amount > 0m),
            ];
        }
    }

    /// <param name="scheme">Gold or silver — <see cref="TaxScheme.Standard"/> has no metal to split out.</param>
    /// <param name="total">What the customer paid, VAT included.</param>
    /// <param name="laborSharePercent">The share of it that is workmanship — below 100; above 0 too, but where the metal is exempt.</param>
    /// <param name="vatPercent">The rate the workmanship carries — one of <see cref="TaxSchemes.AllowedVatPercents"/>.</param>
    /// <param name="items">What was sold, for the invoice's note — or, under <see cref="TaxScheme.GoldExempt"/>, the one name both lines carry.</param>
    public static Result<SpecialBasePlan> Create(
        TaxScheme scheme,
        decimal total,
        string currencyCode,
        decimal laborSharePercent,
        decimal vatPercent,
        IReadOnlyList<InvoicedItem> items
    )
    {
        if (!scheme.SplitsMetal())
            throw new ArgumentException($"{scheme} has no metal to split a total by.", nameof(scheme));

        if (scheme == TaxScheme.GoldExempt && items is not [{ Name: { Length: > 0 } }])
            throw new ArgumentException($"{scheme} names one product, on both its lines.", nameof(items));

        // The share is a figure its validator keeps inside (0, 100): outside it is a bug, not a sale to refuse. Exempt, it
        // may be 0 — the whole total is the exempt metal and the invoice has no workmanship line; under a special base it
        // may not, since the base is the workmanship and an OZELMATRAH invoice without one is no such invoice.
        if (laborSharePercent is < 0m or >= 100m || (laborSharePercent == 0m && scheme != TaxScheme.GoldExempt))
            throw new ArgumentOutOfRangeException(
                nameof(laborSharePercent),
                laborSharePercent,
                "Must be below 100, and above 0 under a special base."
            );

        TaxSchemes.EnsureAllowed(vatPercent);

        if (EnsureLira(currencyCode) is { IsFailure: true } notLira)
            return Result.Failure<SpecialBasePlan>(notLira.Error);

        total = ValuationMath.RoundMoney(total);
        if (total <= 0m)
            return Result.Failure<SpecialBasePlan>(InvoicingErrors.NothingToInvoice);

        var laborGross = ValuationMath.RoundMoney(total * laborSharePercent / 100m);
        var specialBase = NetOf(laborGross, vatPercent);

        return new SpecialBasePlan(
            scheme,
            total,
            laborSharePercent,
            vatPercent,
            specialBase,
            laborGross - specialBase,
            items
        );
    }
}
