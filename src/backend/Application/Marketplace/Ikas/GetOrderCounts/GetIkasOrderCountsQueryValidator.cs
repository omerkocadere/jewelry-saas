using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Ikas.GetOrders;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrderCounts;

public sealed class GetIkasOrderCountsQueryValidator : AbstractValidator<GetIkasOrderCountsQuery>
{
    /// <summary>The picker counts four. Each period is one more count inside a single ikas query, so the list stays short.</summary>
    public const int MaxPeriods = 6;

    public GetIkasOrderCountsQueryValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Periods).NotEmpty().WithName(localizer["PropertyName.Periods"]);

        When(
            x => x.Periods is { Length: > 0 },
            () =>
            {
                RuleFor(x => x.Periods)
                    .Must(periods => periods!.Length <= MaxPeriods)
                    .WithMessage(localizer.Format("Validation.Marketplace.Periods.TooMany", MaxPeriods))
                    .WithName(localizer["PropertyName.Periods"]);

                // Two typed words are counted from one fetch across every period at once, so the periods together
                // keep the list's own limit. That also bounds each period, which lies inside them.
                RuleFor(x => x.Periods)
                    .Must(periods =>
                        periods!.Max(p => p.To).DayNumber - periods!.Min(p => p.From).DayNumber
                        < GetIkasOrdersQueryValidator.MaxDays
                    )
                    .WithMessage(localizer.Format("Validation.Marketplace.DateRange.TooLong", GetIkasOrdersQueryValidator.MaxDays))
                    .WithName(localizer["PropertyName.Periods"]);
            }
        );

        RuleFor(x => x.PackageStatus)
            .Must(status => IkasPackageStatuses.All.Contains(status!))
            .When(x => x.PackageStatus is not null)
            .WithMessage(localizer["Validation.Marketplace.PackageStatus.Invalid"])
            .WithName(localizer["PropertyName.Status"]);

        RuleFor(x => x.SearchTerm).MaximumLength(100).WithName(localizer["PropertyName.SearchTerm"]);
    }
}
