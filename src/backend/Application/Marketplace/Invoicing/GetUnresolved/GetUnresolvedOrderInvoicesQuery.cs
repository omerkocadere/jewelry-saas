using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;

/// <summary>
/// The shop's online orders left without an invoice in its current mode — refused by PayFlex, or not invoiceable here —
/// newest first. Read from our own records, not ikas: ikas does not know our invoice failed. An order really invoiced
/// while the shop was live is not left without one, whatever became of it in the demo or in test. An order the channel
/// cancelled or refunded in full is not left without one either: it needs no invoice any more.
/// </summary>
public sealed record GetUnresolvedOrderInvoicesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<UnresolvedOrderInvoiceDto>>,
        ITenantScoped;

internal sealed class GetUnresolvedOrderInvoicesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetUnresolvedOrderInvoicesQuery, PaginatedList<UnresolvedOrderInvoiceDto>>
{
    public async Task<Result<PaginatedList<UnresolvedOrderInvoiceDto>>> Handle(
        GetUnresolvedOrderInvoicesQuery request,
        CancellationToken cancellationToken
    )
    {
        var mode = await context.GetInvoicingModeAsync(currentUser.TenantId!.Value, cancellationToken);

        // The tenant filter narrows to the shop: the query is ITenantScoped, so a request without a shop never gets here.
        // Orders only: a fiş left without an invoice is seen on the fiş, and the rows here open an order's drawer.
        var invoices = context.Invoices.AsNoTracking();
        var standing = invoices.StandingIn(mode);
        return await invoices
            .Where(i => i.ExternalOrderId != null && i.Mode == mode)
            .Where(i => i.Status == InvoiceStatus.Failed || i.Status == InvoiceStatus.Unissuable)
            // The channel cancelled or refunded the whole order: there is nothing left to invoice, so it needs no answer.
            // An order closed in part still has lines that stand, and stays.
            .Where(i => i.ChannelClosure == null || !OrderClosures.Full.Contains(i.ChannelClosure.Value))
            // Its real invoice, if it has one, is what the order's drawer shows (InvoiceQueries): no other row counts then.
            .Where(i =>
                !standing.Any(real =>
                    real.Id != i.Id && real.Channel == i.Channel && real.ExternalOrderId == i.ExternalOrderId
                )
            )
            .OrderByDescending(i => i.Created)
            .ThenByDescending(i => i.Id)
            .Select(i => new UnresolvedOrderInvoiceDto(
                i.Id,
                i.ExternalOrderId!,
                i.SourceNumber,
                i.Status,
                i.Origin,
                i.ErrorCode,
                i.ErrorMessage,
                i.Total,
                i.LastModified ?? i.Created
            ))
            .PageByAsync(request, cancellationToken);
    }
}
