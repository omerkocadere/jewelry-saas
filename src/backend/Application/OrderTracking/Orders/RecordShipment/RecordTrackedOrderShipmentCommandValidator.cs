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

        // Each day becomes the shop's midnight, which the calendar's edges cannot hold.
        RuleFor(x => x.ShippedOn).InsideTheCalendar(localizer).WithName(localizer["PropertyName.ShippedOn"]);
        RuleFor(x => x.DeliveredOn).InsideTheCalendar(localizer).WithName(localizer["PropertyName.DeliveredOn"]);
        RuleFor(x => x.ReturnedOn).InsideTheCalendar(localizer).WithName(localizer["PropertyName.ReturnedOn"]);

        // A parcel arrives after it leaves.
        RuleFor(x => x.DeliveredOn)
            .GreaterThanOrEqualTo(x => x.ShippedOn!.Value)
            .WithName(localizer["PropertyName.DeliveredOn"])
            .When(x => x.ShippedOn is not null && x.DeliveredOn is not null);

        // It comes back after it leaves, and a parcel that came back was not delivered.
        RuleFor(x => x.ReturnedOn)
            .Cascade(CascadeMode.Stop)
            .Must((command, _) => command.DeliveredOn is null)
            .WithMessage(localizer["Validation.OrderTracking.Shipment.DeliveredAndReturned"])
            .GreaterThanOrEqualTo(x => x.ShippedOn!.Value)
            .When(x => x.ShippedOn is not null, ApplyConditionTo.CurrentValidator)
            .WithName(localizer["PropertyName.ReturnedOn"])
            .When(x => x.ReturnedOn is not null);
    }
}
