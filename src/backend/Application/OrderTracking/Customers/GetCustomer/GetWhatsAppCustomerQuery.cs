using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.GetCustomer;

/// <summary>A customer record as the dialog edits it, and as "Yeni sipariş" fills the order form with.</summary>
public sealed record WhatsAppCustomerDto(
    int Id,
    string CustomerName,
    string Phone,
    string? City,
    string? District,
    string? AddressLine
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
            .Select(c => new WhatsAppCustomerDto(c.Id, c.Name, c.Phone, c.City, c.District, c.AddressLine))
            .FirstOrDefaultAsync(cancellationToken);
        return customer is null ? Result.Failure<WhatsAppCustomerDto>(OrderTrackingErrors.CustomerNotFound) : customer;
    }
}
