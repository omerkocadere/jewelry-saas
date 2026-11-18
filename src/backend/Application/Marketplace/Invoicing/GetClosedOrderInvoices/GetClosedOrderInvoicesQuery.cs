using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetClosedOrderInvoices;

/// <summary>
/// The tenant's online orders that ikas cancelled or refunded, all or in part, after their invoice was sent — each
/// still standing at GİB until the owner answers for it (a credit note, or nothing) and presses "Hallettim". Newest
/// closure first. <see cref="QueryParamsBase.SearchTerm"/> is the start of an order's number, as the tenant reads it.
/// </summary>
/// <remarks>
/// Read from our own records, which is where the closure was noticed (<see cref="Invoice.RecordClosure"/>): the rows
/// <see cref="InvoiceQueries.InClosureTab"/> reads.
/// </remarks>
public sealed record GetClosedOrderInvoicesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<ClosedOrderInvoiceDto>>,
        ITenantScoped
{
    /// <summary>Which of the four kinds of closure; left null all are read.</summary>
    public OrderClosure? Closure { get; init; }

    /// <summary>First day, by when the closure was noticed — the tenant's day, in Istanbul. Nullable because minimal-API binding makes a non-nullable value type on an <c>[AsParameters]</c> record required.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day, inclusive — the tenant's day, in Istanbul.</summary>
    public DateOnly? To { get; init; }
}

internal sealed class GetClosedOrderInvoicesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetClosedOrderInvoicesQuery, PaginatedList<ClosedOrderInvoiceDto>>
{
    public async Task<Result<PaginatedList<ClosedOrderInvoiceDto>>> Handle(
        GetClosedOrderInvoicesQuery request,
        CancellationToken cancellationToken
    )
    {
        var mode = await context.GetInvoicingModeAsync(currentUser.TenantId!.Value, cancellationToken);

        // Days in, instants out, cut at the tenant's midnight as GetInvoicesQuery does: a closure noticed at 01:30 in
        // Istanbul belongs to that day, not to the UTC day before. The validator keeps both ends inside the calendar.
        var fromUtc = request.From?.AtTenantMidnight();
        var toExclusiveUtc = request.To?.AddDays(1).AtTenantMidnight();

        // The tenant filter narrows to the tenant: the query is ITenantScoped, so a request without a tenant never gets
        // here. One row for each order: a demo's or a test one is the order's invoice only until a real one stands
        // beside it.
        return await context
            .Invoices.AsNoTracking()
            .OnePerSaleIn(mode)
            .InClosureTab()
            .WhereIf(request.Closure, i => i.ChannelClosure == request.Closure!.Value)
            .WhereIf(fromUtc, i => i.ChannelClosedAt >= fromUtc!.Value)
            .WhereIf(toExclusiveUtc, i => i.ChannelClosedAt < toExclusiveUtc!.Value)
            .WithNumberStartingWith(request.SearchTerm)
            .OrderByDescending(i => i.ChannelClosedAt)
            .ThenByDescending(i => i.Id)
            .Select(i => new ClosedOrderInvoiceDto(
                i.Id,
                i.ExternalOrderId!,
                i.SourceNumber,
                i.InvoiceNumber,
                i.ChannelClosure!.Value,
                i.ChannelClosedAt!.Value,
                i.Total
            ))
            .PageByAsync(request, cancellationToken);
    }
}
