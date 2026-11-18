using System.Text.Json.Serialization;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.TenantInvoicing.Common;
using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.TenantInvoicing.ChangeMode;

/// <summary>Moves a tenant's invoices to the demo, PayFlex's test environment, or live invoicing.</summary>
/// <remarks>
/// Always switches the tenant's automatic invoicing off: the mode is part of what makes an order's invoice unique, so the run
/// left on would invoice every order since it was switched on again, in the new mode. The owner switches it back on.
/// </remarks>
/// <param name="TenantId">The tenant. Taken from the route.</param>
public sealed record ChangeTenantInvoicingModeCommand([property: JsonIgnore] int TenantId, InvoicingMode Mode)
    : ICommand<TenantInvoicingDto>;

internal sealed class ChangeTenantInvoicingModeCommandHandler(
    TenantInvoicingService tenants,
    InvoicingSettingsService settings
) : ICommandHandler<ChangeTenantInvoicingModeCommand, TenantInvoicingDto>
{
    public Task<Result<TenantInvoicingDto>> Handle(
        ChangeTenantInvoicingModeCommand request,
        CancellationToken cancellationToken
    )
    {
        if (settings.EnsureAllowed(request.Mode) is { IsFailure: true } locked)
            return Task.FromResult(Result.Failure<TenantInvoicingDto>(locked.Error));

        return tenants.ChangeAsync(request.TenantId, s => s.ChangeMode(request.Mode), cancellationToken);
    }
}
