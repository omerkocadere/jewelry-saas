using System.Linq.Expressions;
using FluentValidation.Results;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.RecordShipment;

public sealed class RecordTrackedOrderShipmentCommandValidator : AbstractValidator<RecordTrackedOrderShipmentCommand>
{
    private const string PlacedKey = "OrderTracking.Placed";

    /// <summary>
    /// What the rules read of the order before they run: the tenant's day it was placed, and whether the day its parcel
    /// went is ikas's to give.
    /// </summary>
    private sealed record Placed(DateOnly Day, bool IkasHoldsTheShipDay);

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
                            && PlacedOf(validation) is { } placed
                            && on < placed.Day
                        )
                )
                .WithMessage(localizer["Validation.OrderTracking.Day.BeforeOrder"])
                .WithName(localizer[name]);

        ADayOfTheParcel(x => x.ShippedOn, "PropertyName.ShippedOn", followsTheLeaving: false);
        ADayOfTheParcel(x => x.DeliveredOn, "PropertyName.DeliveredOn", followsTheLeaving: true);
        ADayOfTheParcel(x => x.ReturnedOn, "PropertyName.ReturnedOn", followsTheLeaving: true);

        // A carrier or a tracking number is a parcel handed over, and a parcel handed over left on some day: with no day
        // written at all — not the day it left, nor the day it arrived or came back — it is no parcel yet. A delivery or a
        // return on its own is enough, since nobody may have written down when it left. A web order ikas says has left,
        // with no ship day on record, may stay as it is: the day is ikas's to give, and the tenant putting its carrier
        // right has none to type. A parcel with nothing in it is "Kargo bilgisini kaldır", and asks for no day.
        RuleFor(x => x.ShippedOn)
            .NotNull()
            .WithMessage(localizer["Validation.OrderTracking.Shipment.ShipDayRequired"])
            .WithName(localizer["PropertyName.ShippedOn"])
            .When(
                (command, validation) =>
                    HoldsAParcelWithNoDay(command) && PlacedOf(validation)?.IkasHoldsTheShipDay != true
            );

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

    private static bool HoldsAParcelWithNoDay(RecordTrackedOrderShipmentCommand command) =>
        (!string.IsNullOrWhiteSpace(command.Carrier) || !string.IsNullOrWhiteSpace(command.TrackingNumber))
        && command.ShippedOn is null
        && command.DeliveredOn is null
        && command.ReturnedOn is null;

    /// <summary>What was read of the order before the rules; none for an order not found — the handler answers it.</summary>
    private static Placed? PlacedOf(ValidationContext<RecordTrackedOrderShipmentCommand> context) =>
        context.RootContextData.TryGetValue(PlacedKey, out var placed) ? (Placed)placed : null;

    public override async Task<ValidationResult> ValidateAsync(
        ValidationContext<RecordTrackedOrderShipmentCommand> context,
        CancellationToken cancellation = default
    )
    {
        var id = context.InstanceToValidate.OrderId;
        var order = await db
            .TrackedOrders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new
            {
                o.OrderedAt,
                o.Channel,
                o.ChannelStatus,
                o.ShippedAt,
            })
            .FirstOrDefaultAsync(cancellation);
        if (order is not null)
            context.RootContextData[PlacedKey] = new Placed(
                order.OrderedAt.TenantDay(),
                IkasHoldsTheShipDay: order.Channel == OrderChannel.Web
                    && order.ShippedAt is null
                    && order.ChannelStatus
                        is TrackedOrderStatus.Shipped
                            or TrackedOrderStatus.Delivered
                            or TrackedOrderStatus.Returned
            );
        return await base.ValidateAsync(context, cancellation);
    }
}
