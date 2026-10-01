using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrderCounts;

public sealed class GetIkasOrderCountsQueryValidator : AbstractValidator<GetIkasOrderCountsQuery>
{
    /// <summary>The picker counts four. Each period is one more count inside a single ikas query, so the list stays short.</summary>
    public const int MaxPeriods = 6;

    public GetIkasOrderCountsQueryValidator(ILocalizer localizer)
    {
        this.ApplyIkasOrderFilterRules(localizer);

        var periodsName = localizer["PropertyName.Periods"];

        RuleFor(x => x.Periods).NotEmpty().WithName(periodsName);

        When(
            x => x.Periods is { Length: > 0 },
            () =>
            {
                RuleFor(x => x.Periods)
                    .Must(periods => periods!.Length <= MaxPeriods)
                    .WithMessage(localizer.Format("Validation.Marketplace.Periods.TooMany", MaxPeriods))
                    .WithName(periodsName);

                RuleFor(x => x.Periods)
                    .Must(periods => periods!.All(p => IkasOrderFilterRules.IsAskable(p.From) && IkasOrderFilterRules.IsAskable(p.To)))
                    .WithMessage(IkasOrderFilterRules.DayOutOfReach(localizer))
                    .WithName(periodsName);

                // Two typed words are counted from one fetch across every period at once, so the periods together
                // keep the list's own limit. That also bounds each period, which lies inside them.
                RuleFor(x => x.Periods)
                    .Must(periods =>
                        periods!.Max(p => p.To).DayNumber - periods!.Min(p => p.From).DayNumber < IkasOrderFilterRules.MaxDays
                    )
                    .WithMessage(localizer.Format("Validation.Marketplace.DateRange.TooLong", IkasOrderFilterRules.MaxDays))
                    .WithName(periodsName);
            }
        );
    }
}
