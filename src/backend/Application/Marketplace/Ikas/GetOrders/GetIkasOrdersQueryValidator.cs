using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrders;

public sealed class GetIkasOrdersQueryValidator : AbstractValidator<GetIkasOrdersQuery>
{
    public GetIkasOrdersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);
        this.ApplySearchTermRule(100, localizer);
        this.ApplyIkasOrderFilterRules(localizer);

        var fromName = localizer["PropertyName.From"];
        var toName = localizer["PropertyName.To"];
        var outOfReach = IkasOrderFilterRules.DayOutOfReach(localizer);

        // A search reads every day, so the days are judged only when they are what the list is asked for.
        When(
            x => !x.IsSearch,
            () =>
            {
                RuleFor(x => x.From)
                    .NotNull()
                    .Must(day => IkasOrderFilterRules.IsAskable(day!.Value))
                    .When(x => x.From.HasValue, ApplyConditionTo.CurrentValidator)
                    .WithMessage(outOfReach)
                    .WithName(fromName);
                RuleFor(x => x.To)
                    .NotNull()
                    .Must(day => IkasOrderFilterRules.IsAskable(day!.Value))
                    .When(x => x.To.HasValue, ApplyConditionTo.CurrentValidator)
                    .WithMessage(outOfReach)
                    .WithName(toName);
            }
        );

        When(
            x => !x.IsSearch && x.From.HasValue && x.To.HasValue,
            () =>
            {
                // A backwards range is not an empty list, it is a mistake.
                RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithName(toName);

                RuleFor(x => x.To)
                    .Must(
                        (query, to) => to!.Value.DayNumber - query.From!.Value.DayNumber < IkasOrderFilterRules.MaxDays
                    )
                    .When(x => x.To >= x.From)
                    .WithMessage(
                        localizer.Format("Validation.Marketplace.DateRange.TooLong", IkasOrderFilterRules.MaxDays)
                    )
                    .WithName(toName);
            }
        );
    }
}
