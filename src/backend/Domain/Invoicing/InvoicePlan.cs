using System.Globalization;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Domain.Invoicing;

/// <summary>Something sold on what is being invoiced — a product of the order, a piece off the fiş.</summary>
/// <remarks>No personal data: a thing, how many, and what was paid for it. The buyer is read live from where the sale was made.</remarks>
public sealed record InvoicedItem
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public required string Name { get; init; }

    public required decimal Quantity { get; init; }

    /// <summary>
    /// What the customer paid for it, VAT included. Set where the invoice has a line per item
    /// (<see cref="StandardPlan"/>); null where the items are only named in the invoice's note and its money is in the
    /// metal and workmanship lines (<see cref="SpecialBasePlan"/>).
    /// </summary>
    public decimal? Total { get; init; }

    /// <summary>The products as the invoice's note lists them — "Yüzük × 2, Kolye × 1". Null when there are none.</summary>
    public static string? Describe(IReadOnlyCollection<InvoicedItem> items) =>
        items.Count == 0
            ? null
            : string.Join(", ", items.Select(i => $"{i.Name} × {i.Quantity.ToString("0.##", Turkish)}"));
}

/// <summary>What a line of an invoice is.</summary>
/// <remarks>The numbers travel to the screens, so they are never reused or renumbered.</remarks>
public enum InvoiceLineKind
{
    /// <summary>The gold of a special-base invoice: no VAT on it.</summary>
    Gold = 1,

    /// <summary>The workmanship of a special-base invoice: VAT on all of it.</summary>
    Labor = 2,

    /// <summary>The silver of a special-base invoice: no VAT on it.</summary>
    Silver = 3,

    /// <summary>A piece sold, on a standard invoice: VAT on all of it.</summary>
    Goods = 4,
}

/// <summary>One line of an invoice.</summary>
/// <param name="Name">What the invoice prints for it.</param>
/// <param name="Amount">The line without its VAT.</param>
/// <param name="TaxableAmount">
/// What the line's VAT is charged on — its base (<i>matrah</i>): all of it, but for the metal of a special-base invoice,
/// which is outside the base and has none. Set by the plan, which knows the scheme: the gold of an exemption invoice (230)
/// keeps its amount as the base it exempts, at 0% VAT.
/// </param>
public sealed record InvoiceLine(
    InvoiceLineKind Kind,
    string Name,
    decimal Amount,
    decimal VatPercent,
    decimal Vat,
    decimal TaxableAmount
);

/// <summary>
/// What an invoice comes to and how it is taxed: its total, the VAT in it, and the lines that add up to both.
/// </summary>
/// <remarks>
/// <para>Two shapes, because the law has two: <see cref="SpecialBasePlan"/> for gold and silver, where only the
/// workmanship is taxed, and <see cref="StandardPlan"/> for everything else. Every sum closes — the lines' amounts plus
/// <see cref="Vat"/> are <see cref="Total"/>, what the customer paid.</para>
/// <para>Invoices are in Turkish lira; anything else is refused by both.</para>
/// </remarks>
/// <param name="Total">What the customer paid, VAT included.</param>
/// <param name="VatPercent">The rate the taxed part carries — one of <see cref="TaxSchemes.AllowedVatPercents"/>.</param>
/// <param name="Items">What was sold: named in the note of a special-base invoice, the lines of a standard one.</param>
public abstract record InvoicePlan(
    TaxScheme Scheme,
    decimal Total,
    decimal VatPercent,
    decimal Vat,
    IReadOnlyList<InvoicedItem> Items
)
{
    /// <summary>The invoice without its VAT.</summary>
    public decimal TaxExclusive => Total - Vat;

    /// <summary>The invoice's lines, in the order it prints them. A line too small to round to a kuruş is left off.</summary>
    public abstract IReadOnlyList<InvoiceLine> Lines { get; }

    /// <summary>The currency an invoice can be issued in, or why this one cannot.</summary>
    private protected static Result EnsureLira(string currencyCode) =>
        string.Equals(currencyCode, "TRY", StringComparison.OrdinalIgnoreCase)
            ? Result.Success()
            : Result.Failure(InvoicingErrors.UnsupportedCurrency(currencyCode));

    /// <summary>
    /// What <paramref name="gross"/> comes to without the VAT in it, to the kuruş: a price the customer paid, taken
    /// apart from the top down.
    /// </summary>
    /// <remarks>
    /// One copy for both shapes. The VAT of each is what is left over — the gross less this — which is what makes every
    /// sum close; figured in two places, a special-base invoice and a standard one at the same rate could take the
    /// same price apart a kuruş differently.
    /// </remarks>
    private protected static decimal NetOf(decimal gross, decimal vatPercent) =>
        ValuationMath.RoundMoney(gross / (1m + vatPercent / 100m));
}
