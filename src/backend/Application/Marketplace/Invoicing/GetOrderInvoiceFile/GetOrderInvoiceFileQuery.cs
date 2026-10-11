using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetOrderInvoiceFile;

/// <summary>The PDF of the order's invoice from KuyumSmart.</summary>
/// <remarks>
/// Made on request and never stored — it carries the buyer's identity. A demo invoice is drawn here, from what was issued
/// and the buyer as ikas has them now; a PayFlex one is fetched from PayFlex.
/// </remarks>
public sealed record GetOrderInvoiceFileQuery(string OrderId) : IQuery<InvoiceFile>, ITenantScoped;

internal sealed class GetOrderInvoiceFileQueryHandler(
    InvoicingSettingsService invoicingSettings,
    OrderInvoiceIssuer orders,
    InvoiceFiles files,
    ICurrentUser currentUser
) : IQueryHandler<GetOrderInvoiceFileQuery, InvoiceFile>
{
    public async Task<Result<InvoiceFile>> Handle(GetOrderInvoiceFileQuery request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var settings = await invoicingSettings.FindOrDefaultAsync(tenantId, cancellationToken);

        var invoice = await orders.FindAsync(tenantId, request.OrderId, settings.Mode, cancellationToken);
        if (invoice is null)
            return Result.Failure<InvoiceFile>(InvoicingErrors.NotInvoiced);

        return await files.ReadAsync(tenantId, settings, invoice, ReadPartyAsync, cancellationToken);

        // The buyer as ikas has them now: the invoice's row keeps nobody's identity to draw them from.
        async Task<Result<SaleParty>> ReadPartyAsync(CancellationToken ct)
        {
            var order = await orders.ReadOrderAsync(tenantId, request.OrderId, ct);
            return order.IsFailure
                ? Result.Failure<SaleParty>(order.Error)
                : new SaleParty(OrderInvoiceDraft.BuyerOf(order.Value), order.Value.OrderedAt);
        }
    }
}
