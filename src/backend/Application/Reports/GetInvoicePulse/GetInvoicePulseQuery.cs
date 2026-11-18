using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Reports.Common;
using KuyumSmart.Application.Reports.GetSalesReport;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Reports.GetInvoicePulse;

/// <summary>
/// The invoices the tenant issued today, this week and this month: how many, and for how much.
/// </summary>
/// <remarks>
/// <para><b>Not cached, unlike the sales report beside it.</b> An invoice is issued by a button, by the automatic run
/// and by PayFlex answering later, and none of those drops a report's cache tag; a quarter of an hour of "0 fatura"
/// after the owner pressed the button is the wrong trade for one grouped read.</para>
///
/// <para><b>One invoice a sale.</b> A tenant reads the invoices of the mode it is in, and any real one that may stand
/// (<see cref="InvoiceQueries.StandingIn"/>) — so a sale invoiced in the demo and then for real brings two rows, and
/// the real one is its invoice. The other is left out here (<see cref="InvoiceQueries.OnePerSaleIn"/>), as every
/// screen that shows the sale leaves it out.</para>
/// </remarks>
/// <param name="StoreId">
/// Optional store filter. Null = the whole tenant, its online orders with it. A store's invoices are those of its
/// fişler: an online order belongs to no store, and is in no store's figure.
/// </param>
/// <param name="AsOf">
/// The day to count as of, exactly as <c>GetSalesReportQuery.AsOf</c> reads it — the two are asked
/// together and have to mean the same three periods. Null, or a day that has not ended, counts live.
/// </param>
public sealed record GetInvoicePulseQuery(int? StoreId = null, DateOnly? AsOf = null)
    : IQuery<InvoicePulseDto>,
        ITenantScoped;

internal sealed class GetInvoicePulseQueryHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : IQueryHandler<GetInvoicePulseQuery, InvoicePulseDto>
{
    public async Task<Result<InvoicePulseDto>> Handle(GetInvoicePulseQuery request, CancellationToken cancellationToken)
    {
        // The sales report's own rule for a chosen day, so the invoice line and the figures above it
        // never open their periods on two different dates.
        var calendar = SalesCalendar.AsOf(request.AsOf, timeProvider);

        // Locals, so they reach SQL as parameters — as the sales report captures its own.
        var dayStart = calendar.DayStartUtc;
        var weekStart = calendar.WeekStartUtc;
        var monthStart = calendar.MonthStartUtc;
        var pulseStart = calendar.PulseStartUtc;
        var closedAt = calendar.ClosedAtUtc;
        var storeId = request.StoreId;

        // The tenant's mode, and so a tenant to ask it of. The endpoint admits a platform admin with the reports
        // beside it, but unlike them this query is not IOpenToSuperAdmin: a caller who stands in no tenant
        // stands in no invoicing mode either, and TenantValidationBehaviour has refused them by now.
        var mode = await dbContext.GetInvoicingModeAsync(currentUser.TenantId!.Value, cancellationToken);

        // Seeks IX_Invoices_TenantId_IssuedAt, which carries every column read below.
        var issued = dbContext
            .Invoices.AsNoTracking()
            .OnePerSaleIn(mode)
            .Where(i => i.Status == InvoiceStatus.Issued && i.IssuedAt >= pulseStart)
            .WhereIf(closedAt, i => i.IssuedAt < closedAt!.Value)
            .WhereIf(
                storeId,
                i => dbContext.SaleDocuments.Any(d => d.Id == i.SaleDocumentId && d.StoreId == storeId!.Value)
            );

        // The three periods as conditional sums over one set of rows, which is why the set opens at the
        // earliest of them — the arrangement, and the reason, of the sales report's own period query.
        var totals = await issued
            .GroupBy(_ => 1)
            .Select(g => new
            {
                DayCount = g.Count(i => i.IssuedAt >= dayStart),
                DayTotal = g.Sum(i => i.IssuedAt >= dayStart ? i.Total : 0m),
                WeekCount = g.Count(i => i.IssuedAt >= weekStart),
                WeekTotal = g.Sum(i => i.IssuedAt >= weekStart ? i.Total : 0m),
                MonthCount = g.Count(i => i.IssuedAt >= monthStart),
                MonthTotal = g.Sum(i => i.IssuedAt >= monthStart ? i.Total : 0m),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return Result.Success(
            new InvoicePulseDto
            {
                Mode = mode,
                Day = new() { IssuedCount = totals?.DayCount ?? 0, IssuedTotal = totals?.DayTotal ?? 0m },
                Week = new() { IssuedCount = totals?.WeekCount ?? 0, IssuedTotal = totals?.WeekTotal ?? 0m },
                Month = new() { IssuedCount = totals?.MonthCount ?? 0, IssuedTotal = totals?.MonthTotal ?? 0m },
            }
        );
    }
}
