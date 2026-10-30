using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>The invoice-number search box: an invoice found by the end of its number.</summary>
/// <remarks>
/// <para>The end, not the start: every number a tenant draws opens the same way — its three-letter prefix and the year,
/// <c>SUO2026…</c> — so a jeweler reads the last digits off the paper, and the whole number pasted ends with itself.</para>
/// <para>An ending is a leading wildcard (<c>LIKE '%0009'</c>), which no index answers. The table keeps the number reversed
/// as well, in a stored computed column indexed beside <c>TenantId</c>, so the ending becomes a prefix of that column
/// (<c>LIKE '9000%'</c>) and is a seek — never a read of the tenant's every invoice on each keystroke.</para>
/// </remarks>
public static class InvoiceNumberSearch
{
    /// <summary>The shadow column holding <see cref="Invoice.InvoiceNumber"/> reversed — <c>REVERSE([InvoiceNumber])</c>.</summary>
    public const string ReversedNumberColumn = "InvoiceNumberReversed";

    /// <summary>The invoices whose number ends with <paramref name="search"/>; a blank term narrows nothing.</summary>
    /// <remarks>
    /// Upper-cased invariantly: a number is GİB's capitals and digits, and the Turkish collation holds a typed <c>i</c>
    /// apart from <c>I</c>.
    /// </remarks>
    public static IQueryable<Invoice> WithNumberEndingWith(this IQueryable<Invoice> invoices, string? search)
    {
        var term = search?.Trim().ToUpperInvariant();
        var reversed = string.IsNullOrEmpty(term) ? null : string.Concat(term.Reverse());

        return invoices.WhereIf(reversed, i => EF.Property<string>(i, ReversedNumberColumn).StartsWith(reversed!));
    }
}
