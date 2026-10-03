using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>
/// A sale taxed on all of it — a watch, an accessory: every piece sold is a line of its own, its price taken apart into
/// what it costs without VAT and the VAT on that.
/// </summary>
/// <remarks>
/// The price on a fiş has the VAT in it, so each line is figured from the price down, never from a net amount up: the
/// customer paid 12.000, and the invoice must come to 12.000. The totals are the lines' sums — nothing is figured on the
/// invoice's total and spread afterwards — so every sum closes to the kuruş by construction.
/// </remarks>
public sealed record StandardPlan(decimal Total, decimal VatPercent, decimal Vat, IReadOnlyList<InvoicedItem> Items)
    : InvoicePlan(TaxScheme.Standard, Total, VatPercent, Vat, Items)
{
    public override IReadOnlyList<InvoiceLine> Lines => [.. LinesOf(Items, VatPercent)];

    /// <param name="vatPercent">The rate every line carries — one of <see cref="TaxSchemes.AllowedVatPercents"/>.</param>
    /// <param name="items">What was sold, each with what was paid for it (<see cref="InvoicedItem.Total"/>).</param>
    /// <exception cref="ArgumentException">An item carries no price: there is no line to make of it.</exception>
    public static Result<StandardPlan> Create(string currencyCode, decimal vatPercent, IReadOnlyList<InvoicedItem> items)
    {
        TaxSchemes.EnsureAllowed(vatPercent);

        if (items.Any(item => item.Total is null))
            throw new ArgumentException("Every item of a standard invoice carries what was paid for it.", nameof(items));

        if (EnsureLira(currencyCode) is { IsFailure: true } notLira)
            return Result.Failure<StandardPlan>(notLira.Error);

        IReadOnlyList<InvoicedItem> priced = [.. items.Select(item => item with { Total = ValuationMath.RoundMoney(item.Total!.Value) })];
        if (priced.Sum(item => item.Total!.Value) <= 0m)
            return Result.Failure<StandardPlan>(InvoicingErrors.NothingToInvoice);

        return From(vatPercent, priced);
    }

    /// <summary>The plan an invoice was issued under, from what its row keeps: the rate and the items with their prices.</summary>
    public static StandardPlan From(decimal vatPercent, IReadOnlyList<InvoicedItem> items) =>
        new(items.Sum(item => item.Total ?? 0m), vatPercent, LinesOf(items, vatPercent).Sum(line => line.Vat), items);

    /// <summary>A line per item, the price taken apart. A piece given away prints no line.</summary>
    private static IEnumerable<InvoiceLine> LinesOf(IReadOnlyList<InvoicedItem> items, decimal vatPercent) =>
        items
            .Select(item =>
            {
                var gross = item.Total ?? 0m;
                var net = ValuationMath.RoundMoney(gross / (1m + vatPercent / 100m));
                return new InvoiceLine(InvoiceLineKind.Goods, item.LineName, net, vatPercent, gross - net);
            })
            .Where(line => line.Amount > 0m);
}
