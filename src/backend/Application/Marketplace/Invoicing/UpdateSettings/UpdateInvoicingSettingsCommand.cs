using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.UpdateSettings;

/// <summary>Sets the invoicing rule, the seller every invoice names, and the carrier that delivers the orders.</summary>
/// <param name="LaborSharePercent">The share of an order's total that is workmanship, VAT included — above 0, below 100.</param>
/// <param name="Carrier">The cargo company the shop ships with — an e-Arşiv internet sale names it.</param>
public sealed record UpdateInvoicingSettingsCommand(decimal LaborSharePercent, InvoiceSellerDto Seller, InvoiceCarrierDto Carrier)
    : ICommand<InvoicingSettingsDto>,
        ITenantScoped;

internal sealed class UpdateInvoicingSettingsCommandHandler(InvoicingSettingsService settings)
    : ICommandHandler<UpdateInvoicingSettingsCommand, InvoicingSettingsDto>
{
    public Task<Result<InvoicingSettingsDto>> Handle(UpdateInvoicingSettingsCommand request, CancellationToken cancellationToken) =>
        settings.ChangeAsync(
            s =>
            {
                s.UpdateRule(request.LaborSharePercent, request.Seller.ToSeller(), request.Carrier.ToCarrier());
                return Result.Success();
            },
            cancellationToken
        );
}
