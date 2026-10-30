using System.Text.Json.Serialization;
using KuyumSmart.Application.TenantInvoicing.Common;

namespace KuyumSmart.Application.TenantInvoicing.RemovePayFlexAccount;

/// <summary>Forgets a tenant's PayFlex account. A tenant invoicing through it goes back to the demo.</summary>
/// <param name="TenantId">The tenant. Taken from the route.</param>
public sealed record RemoveTenantPayFlexAccountCommand([property: JsonIgnore] int TenantId)
    : ICommand<TenantInvoicingDto>;

internal sealed class RemoveTenantPayFlexAccountCommandHandler(TenantInvoicingService tenants)
    : ICommandHandler<RemoveTenantPayFlexAccountCommand, TenantInvoicingDto>
{
    public Task<Result<TenantInvoicingDto>> Handle(
        RemoveTenantPayFlexAccountCommand request,
        CancellationToken cancellationToken
    ) => tenants.ChangeAsync(request.TenantId, s => s.ClearPayFlexAccount(), cancellationToken);
}
