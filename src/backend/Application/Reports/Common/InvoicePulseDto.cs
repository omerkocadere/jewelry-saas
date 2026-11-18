using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>The invoices issued over one pulse period: how many, and what they came to.</summary>
public record InvoicePulseTotalsDto
{
    public int IssuedCount { get; init; }

    /// <summary>The invoices' totals, VAT included — what the customers paid. Lira: nothing else is invoiced.</summary>
    public decimal IssuedTotal { get; init; }
}

/// <summary>
/// What the tenant invoiced today, this week and this month — the dashboard's answer to "kaç fatura kestim, kaç
/// liralık".
/// </summary>
/// <remarks>
/// <para><b>Issued only.</b> An invoice still on its way, one PayFlex refused and one that could not be made are not
/// invoices yet; the screens that list them say so, and counting them here would report money as invoiced that is
/// not.</para>
///
/// <para><b>The same three windows the sales report cuts</b> (<c>SalesCalendar</c>), so "this week" on the invoice
/// line and on the figures above it is one week.</para>
/// </remarks>
public record InvoicePulseDto
{
    /// <summary>
    /// The mode the tenant invoices in. A demo's invoices and a test's are counted like any other, and the screen has
    /// to be able to say which they are — "3 fatura" over a demo is not three invoices at the tax office.
    /// </summary>
    public InvoicingMode Mode { get; init; }

    public InvoicePulseTotalsDto Day { get; init; } = new();
    public InvoicePulseTotalsDto Week { get; init; } = new();
    public InvoicePulseTotalsDto Month { get; init; } = new();
}
