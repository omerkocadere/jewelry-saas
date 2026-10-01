using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrders;

public sealed class GetIkasOrdersQueryValidator : AbstractValidator<GetIkasOrdersQuery>
{
    public GetIkasOrdersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplyIkasOrderFilterRules(localizer);

        RuleFor(x => x.From).NotNull().WithName(localizer["PropertyName.From"]);
        RuleFor(x => x.To).NotNull().WithName(localizer["PropertyName.To"]);

        When(
            x => x.From.HasValue && x.To.HasValue,
            () =>
            {
                // A backwards range is not an empty list, it is a mistake.
                RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithName(localizer["PropertyName.To"]);

                RuleFor(x => x.To)
                    .Must((query, to) => to!.Value.DayNumber - query.From!.Value.DayNumber < IkasOrderFilterRules.MaxDays)
                    .When(x => x.To >= x.From)
                    .WithMessage(localizer.Format("Validation.Marketplace.DateRange.TooLong", IkasOrderFilterRules.MaxDays))
                    .WithName(localizer["PropertyName.To"]);
            }
        );
    }
}
