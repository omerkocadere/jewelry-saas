using KuyumSmart.Application.Marketplace.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.ChangeMode;

/// <summary>Moves the shop's invoices to the demo, PayFlex's test environment, or live invoicing.</summary>
/// <remarks>
/// Always switches automatic invoicing off: the mode is part of what makes an order's invoice unique, so the run left on
/// would invoice every order since it was switched on again, in the new mode. The owner switches it back on from now.
/// </remarks>
public sealed record ChangeInvoicingModeCommand(InvoicingMode Mode) : ICommand<InvoicingSettingsDto>, ITenantScoped;

internal sealed class ChangeInvoicingModeCommandHandler(InvoicingSettingsService settings, OrderInvoiceIssuer issuer)
    : ICommandHandler<ChangeInvoicingModeCommand, InvoicingSettingsDto>
{
    public async Task<Result<InvoicingSettingsDto>> Handle(ChangeInvoicingModeCommand request, CancellationToken cancellationToken)
    {
        if (issuer.EnsureAllowed(request.Mode) is { IsFailure: true } locked)
            return Result.Failure<InvoicingSettingsDto>(locked.Error);

        return await settings.ChangeAsync(s => s.ChangeMode(request.Mode), cancellationToken);
    }
}
