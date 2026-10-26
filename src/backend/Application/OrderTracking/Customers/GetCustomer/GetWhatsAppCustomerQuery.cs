using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetCustomer;

/// <summary>A customer record as the drawer shows it, the form edits it, and "Yeni sipariş" fills the order form with.</summary>
/// <param name="Key">The phone and folded name — the order list's "one customer" filter.</param>
/// <param name="OrderCount">Their WhatsApp purchases: new sales, not cancelled.</param>
/// <param name="ReturnCount">Their orders that came back, either channel.</param>
/// <param name="AllOrders">Every WhatsApp order of theirs, any state — a record with one is not deleted.</param>
public sealed record WhatsAppCustomerDto(
    int Id,
    string CustomerName,
    string Phone,
    string? City,
    string? District,
    string? AddressLine,
    string? Note,
    string Key,
    int OrderCount,
    int ReturnCount,
    int AllOrders
);

/// <summary>One WhatsApp customer.</summary>
public sealed record GetWhatsAppCustomerQuery(int Id) : IQuery<WhatsAppCustomerDto>, ITenantScoped;

internal sealed class GetWhatsAppCustomerQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetWhatsAppCustomerQuery, WhatsAppCustomerDto>
{
    public async Task<Result<WhatsAppCustomerDto>> Handle(
        GetWhatsAppCustomerQuery request,
        CancellationToken cancellationToken
    )
    {
        var customer = await context
            .WhatsAppCustomers.Where(c => c.Id == request.Id)
            .Select(c => new WhatsAppCustomerDto(
                c.Id,
                c.Name,
                c.Phone,
                c.City,
                c.District,
                c.AddressLine,
                c.Note,
                c.Key,
                context.TrackedOrders.Count(o =>
                    o.CustomerId == c.Id && o.Kind == OrderKind.NewSale && o.Status != TrackedOrderStatus.Cancelled
                ),
                context.TrackedOrders.Count(o =>
                    o.Status == TrackedOrderStatus.Returned
                    && (o.CustomerId == c.Id || (o.Channel == OrderChannel.Web && o.CustomerKey == c.Key))
                ),
                context.TrackedOrders.Count(o => o.CustomerId == c.Id)
            ))
            .FirstOrDefaultAsync(cancellationToken);
        return customer is null ? Result.Failure<WhatsAppCustomerDto>(OrderTrackingErrors.CustomerNotFound) : customer;
    }
}
