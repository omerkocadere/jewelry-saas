using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Customers.UpdateCustomer;

/// <summary>
/// "Müşteriyi düzenle": the name and phone set right in one place — every WhatsApp order of theirs follows — and the last
/// address, the record's own (a shipped parcel went where it went). Set to another recorded customer's phone and name,
/// the two are one only on the tenant's word (<see cref="Merge"/>); without it the save is refused.
/// </summary>
public sealed record UpdateWhatsAppCustomerCommand : ICommand, ITenantScoped, IWhatsAppCustomerForm
{
    public int Id { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string? City { get; init; }
    public string? District { get; init; }
    public string? AddressLine { get; init; }
    public string? Note { get; init; }

    /// <summary>"Birleştir": this record goes into the customer already recorded under the new phone and name.</summary>
    public bool Merge { get; init; }
}

internal sealed class UpdateWhatsAppCustomerCommandHandler(IApplicationDbContext context, TimeProvider timeProvider)
    : ICommandHandler<UpdateWhatsAppCustomerCommand>
{
    public async Task<Result> Handle(UpdateWhatsAppCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);
        if (customer is null)
            return Result.Failure(OrderTrackingErrors.CustomerNotFound);

        var phone = WhatsAppCustomerFormRules.PhoneOf(request);
        var key = TrackedOrder.KeyOf(request.CustomerName, phone);
        var other =
            key == customer.Key
                ? null
                : await context.WhatsAppCustomers.FirstOrDefaultAsync(c => c.Key == key, cancellationToken);
        if (other is not null && !request.Merge)
            return Result.Failure(OrderTrackingErrors.CustomerExists);

        var now = timeProvider.GetUtcNow();
        // The note as the dialog leaves it — on a merge it travels to the kept record with this one's orders.
        customer.SetNote(request.Note);
        var place = WhatsAppCustomerFormRules.PlaceOf(request);
        var moved = place != (customer.City, customer.District, customer.AddressLine);

        if (other is not null)
        {
            // One person, one record: the other keeps its spelling and, unless this dialog changed it, its address.
            var merged = await WhatsAppCustomers.MergeAsync(context, customer, other, now, cancellationToken);
            if (merged.IsFailure)
                return merged;
            if (moved)
                other.SetAddress(place.City, place.District, place.AddressLine, now);
        }
        else
        {
            // Only a spelling this dialog changed is written on the orders: an address alone leaves them as they are.
            if (request.CustomerName.Trim() != customer.Name || phone != customer.Phone)
                await WhatsAppCustomers.RenameAsync(
                    context,
                    customer,
                    request.CustomerName,
                    phone,
                    now,
                    cancellationToken
                );
            if (moved)
                customer.SetAddress(place.City, place.District, place.AddressLine, now);
        }

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
