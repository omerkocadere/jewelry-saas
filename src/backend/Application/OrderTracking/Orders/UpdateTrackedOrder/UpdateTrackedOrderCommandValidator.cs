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

        // As on a new order: never a day to come; a few minutes of clock between the phone and the server can.
        RuleFor(x => x.OrderedAt)
            .LessThanOrEqualTo(_ => timeProvider.GetUtcNow().AddMinutes(10))
            .WithName(localizer["PropertyName.OrderedAt"])
            .When(x => x.OrderedAt is not null);

        // A web order's total is typed, not summed: money, as every other figure of the form. None is no change.
        RuleFor(x => x.Total)
            .InclusiveBetween(0m, TrackedOrderFormRules.MaxMoney)
            .WithName(localizer["PropertyName.Amount"]);

        TrackedOrderFormRules.Apply(this, localizer);
        RuleFor(x => x.CustomerChange).IsInEnum().WithName(localizer["PropertyName.CustomerChange"]);
    }

    /// <summary>
    /// Reads the customer the order holds first, so a field the shop left as it is passes as it stands
    /// (<see cref="TrackedOrderFormRules"/>). An order not found holds nothing: the handler answers it.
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
            .Select(o => new OrderCustomer(o.CustomerName, o.Phone, o.City, o.District, o.AddressLine))
            .FirstOrDefaultAsync(cancellation);
        if (held is not null)
            TrackedOrderFormRules.HoldCustomer(context, held);
        return await base.ValidateAsync(context, cancellation);
    }
}
