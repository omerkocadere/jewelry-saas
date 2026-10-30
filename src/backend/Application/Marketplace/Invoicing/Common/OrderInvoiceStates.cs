using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>Our invoices for orders read from ikas — what the order list and the drawer show beside ikas's own.</summary>
/// <remarks>Read in the tenant's own scope: its ikas list and order drawer are its own requests.</remarks>
public sealed class OrderInvoiceStates(IApplicationDbContext context)
{
    /// <summary>
    /// The invoice of each of these orders for the tenant in the mode it is in, by order id (<see cref="InvoiceQueries"/>):
    /// a demo's is not shown once the tenant invoices through PayFlex, a real one is shown from every mode.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, InvoiceStateDto>> ForOrdersAsync(
        int tenantId,
        IReadOnlyCollection<string> orderIds,
        CancellationToken cancellationToken
    )
    {
        if (orderIds.Count == 0)
            return new Dictionary<string, InvoiceStateDto>();

        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);

        var invoices = await context
            .Invoices.AsNoTracking()
            .Where(i => i.Channel == MarketplaceChannel.Ikas && orderIds.Contains(i.ExternalOrderId!))
            .StandingIn(mode)
            .RealFirst()
            .ToListAsync(cancellationToken);

        // Real first, so the first row of an order is its invoice.
        return invoices.DistinctBy(i => i.ExternalOrderId).ToDictionary(i => i.ExternalOrderId!, InvoiceStateDto.From);
    }
}
