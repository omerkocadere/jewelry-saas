using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.AddCustomer;

/// <summary>
/// "Yeni müşteri": a WhatsApp customer recorded before their first order. The same phone and name already recorded is
/// refused — never a second record, never a silent merge.
/// </summary>
public sealed record AddWhatsAppCustomerCommand : ICommand<int>, ITenantScoped, IWhatsAppCustomerForm
{
    public string CustomerName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string? City { get; init; }
    public string? District { get; init; }
    public string? AddressLine { get; init; }
    public string? Note { get; init; }
}

internal sealed class AddWhatsAppCustomerCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<AddWhatsAppCustomerCommand, int>
{
    public async Task<Result<int>> Handle(AddWhatsAppCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = WhatsAppCustomer.Create(request.CustomerName, WhatsAppCustomerFormRules.PhoneOf(request));
        if (await ExistsAsync(customer.Key, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.CustomerExists);

        var (city, district, line) = WhatsAppCustomerFormRules.PlaceOf(request);
        if (city is not null || district is not null || line is not null)
            customer.SetAddress(city, district, line, timeProvider.GetUtcNow());

        customer.SetNote(request.Note);
        context.WhatsAppCustomers.Add(customer);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Another tab added them at the same moment: the unique key kept the second record out. Asked of the
            // database, not the exception — anything else is a real failure.
            if (await ExistsAsync(customer.Key, CancellationToken.None))
                return Result.Failure<int>(OrderTrackingErrors.CustomerExists);
            throw;
        }
        return customer.Id;
    }

    private Task<bool> ExistsAsync(string key, CancellationToken cancellationToken) =>
        context.WhatsAppCustomers.AsNoTracking().AnyAsync(c => c.Key == key, cancellationToken);
}
