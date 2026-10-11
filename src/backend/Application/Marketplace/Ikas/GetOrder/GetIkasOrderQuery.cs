using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrder;

/// <summary>One ikas order in full: billing address, lines, totals and the invoices recorded on it.</summary>
public sealed record GetIkasOrderQuery(string OrderId) : IQuery<IkasOrderDetailDto>, ITenantScoped;

internal sealed class GetIkasOrderQueryHandler(
    IkasCredentialsReader credentialsReader,
    IIkasClient ikas,
    OrderInvoiceStates invoices,
    ICurrentUser currentUser
)
    : IQueryHandler<GetIkasOrderQuery, IkasOrderDetailDto>
{
    public async Task<Result<IkasOrderDetailDto>> Handle(GetIkasOrderQuery request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<IkasOrderDetailDto>(credentials.Error);

        var order = await ikas.GetOrderAsync(credentials.Value, request.OrderId, cancellationToken);
        if (order.IsFailure)
            return order;

        var states = await invoices.ForOrdersAsync(tenantId, [order.Value.Id], cancellationToken);
        return order.Value with { Invoice = states.GetValueOrDefault(order.Value.Id) };
    }
}
