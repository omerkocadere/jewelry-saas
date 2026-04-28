namespace KuyumSmart.Application.Subscriptions.ChangeSeatCount;

public sealed class ChangeSeatCountCommandValidator : AbstractValidator<ChangeSeatCountCommand>
{
    public ChangeSeatCountCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.TenantId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.TenantId.Invalid"])
            .WithName(localizer["PropertyName.TenantId"]);

        RuleFor(x => x.NewSeatCount)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.Subscription.SeatCount.Invalid"])
            .WithName(localizer["PropertyName.SeatCount"]);
    }
}
