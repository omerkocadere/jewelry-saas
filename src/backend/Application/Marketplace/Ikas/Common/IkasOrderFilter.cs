namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>The filters the ikas list and its counts are both asked with — so both are refused by the same rules.</summary>
public interface IIkasOrderFilter
{
    /// <summary>ikas <c>OrderPackageStatusEnum</c> — where the parcel is. Null for every status.</summary>
    string? PackageStatus { get; }

    /// <summary>The list's search box: an order number, a name, or both.</summary>
    string? SearchTerm { get; }
}

/// <summary>The rules every <see cref="IIkasOrderFilter"/> query shares.</summary>
internal static class IkasOrderFilterRules
{
    /// <summary>
    /// The longest span of days one question may cover. ikas pages it anyway; the cap keeps a mistyped year from paging
    /// through a shop's whole history on a phone.
    /// </summary>
    public const int MaxDays = 366;

    /// <summary>
    /// A day a question may name: inside the calendar every day-shaped filter shares (<see cref="DateRangeRules"/>). No
    /// shop has an online order from before 2000, and the calendar's own edges cannot be asked at all: its last day has
    /// no next midnight to close the range at, its first no Istanbul midnight — a 500, where a day out of reach should be
    /// a 400.
    /// </summary>
    public static bool IsAskable(DateOnly day) => DateRangeRules.IsInside(day);

    /// <summary>"Dates must fall between the years 2000 and 2099."</summary>
    public static string DayOutOfReach(ILocalizer localizer) => DateRangeRules.OutOfRange(localizer);

    public static void ApplyIkasOrderFilterRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : IIkasOrderFilter
    {
        validator
            .RuleFor(x => x.PackageStatus)
            .Must(status => IkasPackageStatuses.All.Contains(status!))
            .When(x => x.PackageStatus is not null)
            .WithMessage(localizer["Validation.Marketplace.PackageStatus.Invalid"])
            .WithName(localizer["PropertyName.Status"]);

        validator.RuleFor(x => x.SearchTerm).MaximumLength(100).WithName(localizer["PropertyName.SearchTerm"]);
    }
}
