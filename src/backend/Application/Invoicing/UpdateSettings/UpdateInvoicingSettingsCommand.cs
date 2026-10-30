using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Application.Invoicing.UpdateSettings;

/// <summary>Sets the invoicing rule, the seller every invoice names, and the carrier that delivers the online orders.</summary>
/// <param name="LaborSharePercent">
/// The share of a gold or silver sale's total that is workmanship, VAT included — above 0, below 100. The automatic run
/// invoices an online order at it; an order issued by hand, and a fiş, start from it. Empty for a tenant that types the
/// share on each invoice.
/// </param>
/// <param name="OnlineItemName">What an online order's invoice calls what was sold — one name for every order. Empty for a tenant that sells nothing online.</param>
/// <param name="Carrier">The cargo company the tenant ships with — an e-Arşiv internet sale names it. Empty for a tenant that ships nothing.</param>
/// <remarks>
/// Only the seller is asked of every tenant. The share, the item name, the web address and the carrier are what an online order's invoice
/// needs on top: left empty, the tenant's fişler can still be invoiced, and its online orders cannot.
/// </remarks>
public sealed record UpdateInvoicingSettingsCommand(
    decimal? LaborSharePercent,
    string OnlineItemName,
    InvoiceSellerDto Seller,
    InvoiceCarrierDto Carrier
) : ICommand<InvoicingSettingsDto>, ITenantScoped;

internal sealed class UpdateInvoicingSettingsCommandHandler(InvoicingSettingsService settings, ICurrentUser currentUser)
    : ICommandHandler<UpdateInvoicingSettingsCommand, InvoicingSettingsDto>
{
    public async Task<Result<InvoicingSettingsDto>> Handle(
        UpdateInvoicingSettingsCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var changed = await settings.ChangeAsync(
            tenantId,
            s =>
                s.UpdateRule(
                    request.LaborSharePercent,
                    request.OnlineItemName.Trim(),
                    request.Seller.ToSeller(),
                    request.Carrier.ToCarrier()
                ),
            cancellationToken
        );

        return changed.Map(s => settings.Describe(tenantId, s));
    }
}
