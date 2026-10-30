using System.Linq.Expressions;
using FluentValidation.Results;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.RecordShipment;

public sealed class RecordTrackedOrderShipmentCommandValidator : AbstractValidator<RecordTrackedOrderShipmentCommand>
{
    private const string OrderDayKey = "OrderTracking.OrderDay";

    private readonly IApplicationDbContext db;

    public RecordTrackedOrderShipmentCommandValidator(
        ILocalizer localizer,
        TimeProvider timeProvider,
        IApplicationDbContext context
    )
    {
        db = context;

        RuleFor(x => x.Carrier)
            .MaximumLength(TrackedOrder.CarrierMaxLength)
            .WithName(localizer["PropertyName.Carrier"]);
        RuleFor(x => x.TrackingNumber)
            .MaximumLength(TrackedOrder.TrackingNumberMaxLength)
            .WithName(localizer["PropertyName.TrackingNumber"]);

        // Each day becomes the tenant's midnight, which the calendar's edges cannot hold. Whatever happened to the parcel
        // has happened, so no day is after today. The day it left is the one day with no lower bound: an order is often
        // typed after its parcel went, so it may be before the order's day. What follows the leaving — delivery, return —
        // runs from the day it left; with none written, the order's day stands in for it, so a day may stay empty but
        // never run out of that order.
        void ADayOfTheParcel(
            Expression<Func<RecordTrackedOrderShipmentCommand, DateOnly?>> day,
            string name,
            bool followsTheLeaving
        ) =>
            RuleFor(day)
                .Cascade(CascadeMode.Stop)
                .InsideTheCalendar(localizer)
                .Must(on => !(on > timeProvider.GetTenantToday()))
                .WithMessage(localizer["Validation.OrderTracking.Day.InFuture"])
                .Must(
                    (command, on, validation) =>
                        !(
                            followsTheLeaving
                            && command.ShippedOn is null
                            && OrderDayOf(validation) is { } placed
                            && on < placed
                        )
                )
                .WithMessage(localizer["Validation.OrderTracking.Day.BeforeOrder"])
                .WithName(localizer[name]);

        ADayOfTheParcel(x => x.ShippedOn, "PropertyName.ShippedOn", followsTheLeaving: false);
        ADayOfTheParcel(x => x.DeliveredOn, "PropertyName.DeliveredOn", followsTheLeaving: true);
        ADayOfTheParcel(x => x.ReturnedOn, "PropertyName.ReturnedOn", followsTheLeaving: true);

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

    /// <summary>The tenant's day the order was placed on, read before the rules; none for an order not found — the handler answers it.</summary>
    private static DateOnly? OrderDayOf(ValidationContext<RecordTrackedOrderShipmentCommand> context) =>
        context.RootContextData.TryGetValue(OrderDayKey, out var day) ? (DateOnly)day : null;

    public override async Task<ValidationResult> ValidateAsync(
        ValidationContext<RecordTrackedOrderShipmentCommand> context,
        CancellationToken cancellation = default
    )
    {
        var id = context.InstanceToValidate.OrderId;
        var orderedAt = await db
            .TrackedOrders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => (DateTimeOffset?)o.OrderedAt)
            .FirstOrDefaultAsync(cancellation);
        if (orderedAt is { } placed)
            context.RootContextData[OrderDayKey] = placed.TenantDay();
        return await base.ValidateAsync(context, cancellation);
    }
}
