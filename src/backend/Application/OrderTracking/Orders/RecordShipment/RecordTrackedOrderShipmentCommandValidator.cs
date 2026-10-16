using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.RecordShipment;

public sealed class RecordTrackedOrderShipmentCommandValidator : AbstractValidator<RecordTrackedOrderShipmentCommand>
{
    public RecordTrackedOrderShipmentCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Carrier)
            .MaximumLength(TrackedOrder.CarrierMaxLength)
            .WithName(localizer["PropertyName.Carrier"]);
        RuleFor(x => x.TrackingNumber)
            .MaximumLength(TrackedOrder.TrackingNumberMaxLength)
            .WithName(localizer["PropertyName.TrackingNumber"]);

        // A parcel arrives after it leaves.
        RuleFor(x => x.DeliveredOn)
            .GreaterThanOrEqualTo(x => x.ShippedOn!.Value)
            .WithName(localizer["PropertyName.DeliveredOn"])
            .When(x => x.ShippedOn is not null && x.DeliveredOn is not null);
    }
}
