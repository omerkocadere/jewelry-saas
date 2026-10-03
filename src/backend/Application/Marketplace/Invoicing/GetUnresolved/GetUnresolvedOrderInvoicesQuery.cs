using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetUnresolved;

/// <summary>
/// The shop's online orders left without an invoice in its current mode — refused by PayFlex, or not invoiceable here —
/// newest first. Read from our own records, not ikas: ikas does not know our invoice failed.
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
        return await context
            .Invoices.AsNoTracking()
            .Where(i => i.ExternalOrderId != null && i.Mode == mode)
            .Where(i => i.Status == InvoiceStatus.Failed || i.Status == InvoiceStatus.Unissuable)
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
