using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrders;

public sealed class GetIkasOrdersQueryValidator : AbstractValidator<GetIkasOrdersQuery>
{
    /// <summary>
    /// The longest range one query may span. ikas pages it anyway; the cap keeps a mistyped year from paging
    /// through a shop's whole history on a phone.
    /// </summary>
    public const int MaxDays = 366;

    public GetIkasOrdersQueryValidator(ILocalizer localizer)
    {
        this.ApplyPagingRules(localizer);

        RuleFor(x => x.From).NotNull().WithName(localizer["PropertyName.From"]);
        RuleFor(x => x.To).NotNull().WithName(localizer["PropertyName.To"]);

        When(
            x => x.From.HasValue && x.To.HasValue,
            () =>
            {
                // A backwards range is not an empty list, it is a mistake.
                RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithName(localizer["PropertyName.To"]);

                RuleFor(x => x.To)
                    .Must((query, to) => to!.Value.DayNumber - query.From!.Value.DayNumber < MaxDays)
                    .When(x => x.To >= x.From)
                    .WithMessage(localizer.Format("Validation.Marketplace.DateRange.TooLong", MaxDays))
                    .WithName(localizer["PropertyName.To"]);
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
