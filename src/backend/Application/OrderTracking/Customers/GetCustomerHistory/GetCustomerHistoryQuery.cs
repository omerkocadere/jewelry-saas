using KuyumSmart.Application.OrderTracking.Common;

namespace KuyumSmart.Application.OrderTracking.Customers.GetCustomerHistory;

/// <summary>A customer as the shop knows them: their WhatsApp purchases and their returns, either channel.</summary>
/// <param name="CustomerKey">The key the order list narrows to — these orders, a tap away from the warning.</param>
public sealed record CustomerHistoryDto(int OrderCount, int ReturnCount, string CustomerKey);

/// <summary>
/// The name and phone typed into the entry form, asked of the shop's orders before the order is saved — so a customer
/// whose cash-on-delivery web order came back is warned of as they write on WhatsApp.
/// </summary>
public sealed record GetCustomerHistoryQuery(string Name, string Phone) : IQuery<CustomerHistoryDto>, ITenantScoped;

internal sealed class GetCustomerHistoryQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCustomerHistoryQuery, CustomerHistoryDto>
{
    public async Task<Result<CustomerHistoryDto>> Handle(
        GetCustomerHistoryQuery request,
        CancellationToken cancellationToken
    )
    {
        var key = TrackedOrderFormRules.CustomerKeyOf(request.Name, request.Phone);
        var customerId = await context
            .WhatsAppCustomers.Where(c => c.Key == key)
            .Select(c => (int?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return new CustomerHistoryDto(
            await CustomerHistory.NewSalesBeforeAsync(context, customerId, null, cancellationToken),
            await CustomerHistory.ReturnsAsync(context, customerId, key, null, cancellationToken),
            key
        );
    }
}
