using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>Our invoices for orders read from ikas — what the order list and the drawer show beside ikas's own.</summary>
public sealed class OrderInvoiceStates(IApplicationDbContext context)
{
    /// <summary>
    /// The shop's invoices for these orders in its current mode, by order id. A demo's invoices are not shown once the
    /// shop invoices live — they never stood in the way of a live one, and are not one.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, OrderInvoiceStateDto>> ForOrdersAsync(
        int tenantId,
        IReadOnlyCollection<string> orderIds,
        CancellationToken cancellationToken
    )
    {
        if (orderIds.Count == 0)
            return new Dictionary<string, OrderInvoiceStateDto>();

        var mode =
            await context
                .InvoicingSettings.IgnoreQueryFilters([QueryFilters.Tenant])
                .Where(s => s.TenantId == tenantId)
                .Select(s => (InvoicingMode?)s.Mode)
                .FirstOrDefaultAsync(cancellationToken)
            ?? InvoicingMode.Simulation;

        var invoices = await context
            .OrderInvoices.IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .Where(i =>
                i.TenantId == tenantId
                && i.Channel == MarketplaceChannel.Ikas
                && i.Mode == mode
                && orderIds.Contains(i.ExternalOrderId)
            )
            .ToListAsync(cancellationToken);

        return invoices.ToDictionary(i => i.ExternalOrderId, OrderInvoiceStateDto.From);
    }
}
