using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetCustomer;

/// <summary>A customer record as the drawer shows it, the form edits it, and "Yeni sipariş" fills the order form with.</summary>
/// <param name="Key">The phone and folded name — the order list's "one customer" filter.</param>
/// <param name="OrderCount">Their purchases, either channel: every order not cancelled, a resend after a return included, a repair not.</param>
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
        var customer = await CustomerRow
            .Of(context, context.WhatsAppCustomers.Where(c => c.Id == request.Id))
            .Select(c => new WhatsAppCustomerDto(
                c.Id,
                c.Name,
                c.Phone,
                c.City,
                c.District,
                c.AddressLine,
                c.Note,
                c.Key,
                c.OrderCount,
                c.ReturnCount,
                c.AllOrders
            ))
            .FirstOrDefaultAsync(cancellationToken);
        return customer is null ? Result.Failure<WhatsAppCustomerDto>(OrderTrackingErrors.CustomerNotFound) : customer;
    }
}
