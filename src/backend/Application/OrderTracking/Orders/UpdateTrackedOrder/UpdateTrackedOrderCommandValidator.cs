using FluentValidation.Results;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Orders.UpdateTrackedOrder;

public sealed class UpdateTrackedOrderCommandValidator : AbstractValidator<UpdateTrackedOrderCommand>
{
    private readonly IApplicationDbContext db;

    public UpdateTrackedOrderCommandValidator(
        ILocalizer localizer,
        TimeProvider timeProvider,
        IApplicationDbContext context
    )
    {
        db = context;

        // As on a new order: never a day to come; a few minutes of clock between the phone and the server can. Nor a day
        // after the parcel left, arrived or came back.
        RuleFor(x => x.OrderedAt)
            .Cascade(CascadeMode.Stop)
            .LessThanOrEqualTo(_ => timeProvider.GetUtcNow().AddMinutes(10))
            .Must(
                (_, placed, validation) =>
                    !(HeldDaysOf(validation)?.FirstParcelDay is { } left && placed!.Value.TenantDay() > left)
            )
            .WithMessage(localizer["Validation.OrderTracking.OrderedAt.AfterParcel"])
            .WithName(localizer["PropertyName.OrderedAt"])
            .When(x => x.OrderedAt is not null);

        // The day not to ship before is no earlier than the order — the one the form sets, or the one it holds.
        RuleFor(x => x.SpecialShipDate)
            .Must(
                (form, day, validation) =>
                    !((form.OrderedAt?.TenantDay() ?? HeldDaysOf(validation)?.Ordered) is { } placed && day < placed)
            )
            .WithMessage(localizer["Validation.OrderTracking.Day.BeforeOrder"])
            .WithName(localizer["PropertyName.SpecialShipDate"])
            .When(x => x.SpecialShipDate is not null);

        // A web order's total is typed, not summed: money, as every other figure of the form. None is no change.
        RuleFor(x => x.Total)
            .InclusiveBetween(0m, TrackedOrderFormRules.MaxMoney)
            .WithName(localizer["PropertyName.Amount"]);

        TrackedOrderFormRules.Apply(this, localizer);
        RuleFor(x => x.CustomerChange).IsInEnum().WithName(localizer["PropertyName.CustomerChange"]);
    }

    private const string HeldDaysKey = "OrderTracking.HeldDays";

    /// <summary>The order's day and its parcel's first day, as the order holds them.</summary>
    private sealed record HeldDays(DateOnly Ordered, DateOnly? FirstParcelDay);

    private static HeldDays? HeldDaysOf(ValidationContext<UpdateTrackedOrderCommand> context) =>
        context.RootContextData.TryGetValue(HeldDaysKey, out var days) ? (HeldDays)days : null;

    /// <summary>
    /// Reads what the order holds first: its customer, so a field the tenant left as it is passes as it stands
    /// (<see cref="TrackedOrderFormRules"/>), and its days, which a new order day must not pass. An order not found holds
    /// nothing: the handler answers it.
    /// </summary>
    public override async Task<ValidationResult> ValidateAsync(
        ValidationContext<UpdateTrackedOrderCommand> context,
        CancellationToken cancellation = default
    )
    {
        var id = context.InstanceToValidate.Id;
        var held = await db
            .TrackedOrders.AsNoTracking()
            .Where(o => o.Id == id)
            .Select(o => new
            {
                Customer = new OrderCustomer(o.CustomerName, o.Phone, o.City, o.District, o.AddressLine),
                o.OrderedAt,
                o.ShippedAt,
                o.DeliveredAt,
                o.ReturnedAt,
            })
            .FirstOrDefaultAsync(cancellation);
        if (held is not null)
        {
            TrackedOrderFormRules.HoldCustomer(context, held.Customer);
            DateTimeOffset?[] parcel = [held.ShippedAt, held.DeliveredAt, held.ReturnedAt];
            context.RootContextData[HeldDaysKey] = new HeldDays(
                held.OrderedAt.TenantDay(),
                parcel.Where(at => at is not null).Select(at => (DateOnly?)at!.Value.TenantDay()).Min()
            );
        }
        return await base.ValidateAsync(context, cancellation);
    }
}
