using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Customers.GetCustomerHistory;

/// <summary>A customer as the shop knows them: their WhatsApp purchases and their returns, either channel.</summary>
/// <param name="CustomerKey">The key the order list narrows to — these orders, a tap away from the warning.</param>
/// <param name="CustomerId">Their WhatsApp record, to open; null when only web orders know them.</param>
/// <param name="Note">The shop's note on them, seen while their order is typed.</param>
public sealed record CustomerHistoryDto(
    int OrderCount,
    int ReturnCount,
    string CustomerKey,
    int? CustomerId,
    string? Note
);

/// <summary>
/// The name and phone typed into the entry form, asked of the shop's orders before the order is saved — so a customer
/// whose cash-on-delivery web order came back is warned of as they write on WhatsApp. <paramref name="ExceptOrderId"/>
/// is the order being edited: counted among their orders, as their drawer counts them, but its own return is no warning
/// about the customer.
/// </summary>
public sealed record GetCustomerHistoryQuery(string Name, string Phone, int? ExceptOrderId = null)
    : IQuery<CustomerHistoryDto>,
        ITenantScoped;

internal sealed class GetCustomerHistoryQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCustomerHistoryQuery, CustomerHistoryDto>
{
    public async Task<Result<CustomerHistoryDto>> Handle(
        GetCustomerHistoryQuery request,
        CancellationToken cancellationToken
    )
    {
        var key = TrackedOrderFormRules.CustomerKeyOf(request.Name, request.Phone);
        var customer = await context
            .WhatsAppCustomers.Where(c => c.Key == key)
            .Select(c => new { c.Id, c.Note })
            .FirstOrDefaultAsync(cancellationToken);
        return new CustomerHistoryDto(
            await CustomerHistory.NewSalesBeforeAsync(context, customer?.Id, null, cancellationToken),
            await CustomerHistory.ReturnsAsync(context, customer?.Id, key, request.ExceptOrderId, cancellationToken),
            key,
            customer?.Id,
            customer?.Note
        );
    }
}
