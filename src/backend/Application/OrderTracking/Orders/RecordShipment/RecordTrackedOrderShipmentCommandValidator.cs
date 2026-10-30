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

        // Each day becomes the tenant's midnight, which the calendar's edges cannot hold. Whatever happened to the
        // parcel happened between the day the order was placed and today; a day may stay empty — a parcel delivered on
        // a day nobody wrote down it left — but never out of that order.
        void ADayOfTheParcel(Expression<Func<RecordTrackedOrderShipmentCommand, DateOnly?>> day, string name) =>
            RuleFor(day)
                .Cascade(CascadeMode.Stop)
                .InsideTheCalendar(localizer)
                .Must(on => !(on > timeProvider.GetTenantToday()))
                .WithMessage(localizer["Validation.OrderTracking.Day.InFuture"])
                .Must((_, on, validation) => !(OrderDayOf(validation) is { } placed && on < placed))
                .WithMessage(localizer["Validation.OrderTracking.Day.BeforeOrder"])
                .WithName(localizer[name]);

        ADayOfTheParcel(x => x.ShippedOn, "PropertyName.ShippedOn");
        ADayOfTheParcel(x => x.DeliveredOn, "PropertyName.DeliveredOn");
        ADayOfTheParcel(x => x.ReturnedOn, "PropertyName.ReturnedOn");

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
