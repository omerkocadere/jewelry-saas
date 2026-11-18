using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;

/// <summary>
/// The tenant's online orders left without an invoice in its current mode — refused by PayFlex, or not invoiceable here
/// — newest attempt first. Read from our own records, not ikas: ikas does not know our invoice failed. An order really
/// invoiced while the tenant was live is not left without one, whatever became of it in the demo or in test. An order
/// the channel cancelled or refunded in full is not left without one either: it needs no invoice any more.
/// <see cref="QueryParamsBase.SearchTerm"/> is the start of an order's number, as the tenant reads it.
/// </summary>
public sealed record GetUnresolvedOrderInvoicesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<UnresolvedOrderInvoiceDto>>,
        ITenantScoped
{
    /// <summary>Refused by PayFlex (<see cref="InvoiceStatus.Failed"/>) or not invoiceable here (<see cref="InvoiceStatus.Unissuable"/>); left null both are read.</summary>
    public InvoiceStatus? Status { get; init; }

    /// <summary>First day, by when the order was last tried — the tenant's day, in Istanbul. Nullable because minimal-API binding makes a non-nullable value type on an <c>[AsParameters]</c> record required.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day, inclusive — the tenant's day, in Istanbul.</summary>
    public DateOnly? To { get; init; }
}

internal sealed class GetUnresolvedOrderInvoicesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetUnresolvedOrderInvoicesQuery, PaginatedList<UnresolvedOrderInvoiceDto>>
{
    public async Task<Result<PaginatedList<UnresolvedOrderInvoiceDto>>> Handle(
        GetUnresolvedOrderInvoicesQuery request,
        CancellationToken cancellationToken
    )
    {
        var mode = await context.GetInvoicingModeAsync(currentUser.TenantId!.Value, cancellationToken);

        // Days in, instants out, cut at the tenant's midnight as GetInvoicesQuery does. The validator keeps both ends
        // inside the calendar, so the day after never overflows.
        var fromUtc = request.From?.AtTenantMidnight();
        var toExclusiveUtc = request.To?.AddDays(1).AtTenantMidnight();

        // The tenant filter narrows to the tenant: the query is ITenantScoped, so a request without a tenant never gets
        // here. Orders only: a fiş left without an invoice is seen on the fiş, and the rows here open an order's
        // drawer.
        var invoices = context.Invoices.AsNoTracking();
        var standing = invoices.StandingIn(mode);
        return await invoices
            .Where(i => i.ExternalOrderId != null && i.Mode == mode)
            .Where(i => i.Status == InvoiceStatus.Failed || i.Status == InvoiceStatus.Unissuable)
            .WhereIf(request.Status, i => i.Status == request.Status!.Value)
            // One clock for the period, the date a row shows and the order: the last attempt, which a retry moves. The
            // day GetInvoicesQuery files an attempt under, too.
            .WhereIf(fromUtc, i => i.AttemptedAt >= fromUtc!.Value)
            .WhereIf(toExclusiveUtc, i => i.AttemptedAt < toExclusiveUtc!.Value)
            .WithNumberStartingWith(request.SearchTerm)
            // The channel cancelled or refunded the whole order: there is nothing left to invoice, so it needs no answer.
            // An order closed in part still has lines that stand, and stays.
            .Where(i => i.ChannelClosure == null || !OrderClosures.Full.Contains(i.ChannelClosure.Value))
            // Its real invoice, if it has one, is what the order's drawer shows (InvoiceQueries): no other row counts then.
            .Where(i =>
                !standing.Any(real =>
                    real.Id != i.Id && real.Channel == i.Channel && real.ExternalOrderId == i.ExternalOrderId
                )
            )
            .OrderByDescending(i => i.AttemptedAt)
            .ThenByDescending(i => i.Id)
            .Select(i => new UnresolvedOrderInvoiceDto(
                i.Id,
                i.ExternalOrderId!,
                i.SourceNumber,
                i.Status,
                i.Origin,
                i.ErrorCode,
                i.ErrorMessage,
                i.ChannelClosure,
                i.Total,
                i.AttemptedAt
            ))
            .PageByAsync(request, cancellationToken);
    }
}
