using System.Linq.Expressions;

namespace KuyumSmart.Application.Common.Models;

/// <summary>The rules every day-shaped filter shares: each end a day the calendar can count from, and never backwards.</summary>
/// <remarks>
/// <para><b>Bounded because the handlers do arithmetic on the day.</b> A filter's first day becomes the instant of its
/// midnight, its last day the next midnight, and a report counts hundreds of days back from the day it is read as of. At
/// the calendar's own edges that arithmetic throws: <c>To=9999-12-31</c> has no next midnight, and
/// <c>AsOf=0001-01-02</c> no 400 days before it — each was a 500, logged at Error, for what is only a mistyped date. No
/// tenant has a record outside <see cref="Earliest"/>–<see cref="Latest"/>, and a future day inside them ("this month",
/// asked on the 5th) stays a fair question.</para>
///
/// <para>One copy, beside <see cref="PagingRules"/>, for the reason that one exists: bounds written per validator drift.</para>
/// </remarks>
internal static class DateRangeRules
{
    /// <summary>The first day a filter may name.</summary>
    public static readonly DateOnly Earliest = new(2000, 1, 1);

    /// <summary>The last day a filter may name.</summary>
    public static readonly DateOnly Latest = new(2099, 12, 31);

    /// <summary>A day inside the calendar the handlers count in — see <see cref="Earliest"/>.</summary>
    public static bool IsInside(DateOnly day) => day >= Earliest && day <= Latest;

    /// <summary>"Dates must fall between the years 2000 and 2099."</summary>
    public static string OutOfRange(ILocalizer localizer) =>
        localizer.Format("Validation.DateRange.OutOfRange", Earliest.Year, Latest.Year);

    /// <summary>The day <paramref name="rule"/> names is inside the calendar; an absent one passes.</summary>
    public static IRuleBuilderOptions<T, DateOnly?> InsideTheCalendar<T>(
        this IRuleBuilder<T, DateOnly?> rule,
        ILocalizer localizer
    ) => rule.InclusiveBetween(Earliest, Latest).WithMessage(OutOfRange(localizer));

    /// <summary>
    /// The same for an instant a client sends as the midnight of the day it picked: anywhere from the first day's start to
    /// the last day's end.
    /// </summary>
    public static IRuleBuilderOptions<T, DateTimeOffset?> InsideTheCalendar<T>(
        this IRuleBuilder<T, DateTimeOffset?> rule,
        ILocalizer localizer
    ) =>
        rule.InclusiveBetween(Earliest.AtMidnightUtc(), Latest.AddDays(1).AtMidnightUtc())
            .WithMessage(OutOfRange(localizer));

    /// <summary>A period of days: both ends inside the calendar, and the last never before the first.</summary>
    /// <param name="fromName">The key naming the first end in a message; a query with a second period names its own.</param>
    /// <param name="toName">The key naming the last end in a message.</param>
    public static void ApplyDateRangeRules<T>(
        this AbstractValidator<T> validator,
        Expression<Func<T, DateOnly?>> from,
        Expression<Func<T, DateOnly?>> to,
        ILocalizer localizer,
        string fromName = "PropertyName.From",
        string toName = "PropertyName.To"
    )
    {
        validator.RuleFor(from).InsideTheCalendar(localizer).WithName(localizer[fromName]);
        validator.RuleFor(to).InsideTheCalendar(localizer).WithName(localizer[toName]);

        var fromOf = from.Compile();
        var toOf = to.Compile();

        // A backwards range is not an empty list, it is a mistake. Asked only of a period with both ends: an open one
        // cannot be backwards.
        validator
            .RuleFor(to)
            .GreaterThanOrEqualTo(from)
            .When(x => fromOf(x).HasValue && toOf(x).HasValue)
            .WithName(localizer[toName]);
    }

    /// <summary>The same, for a period a client sends as the midnights of the days it picked.</summary>
    public static void ApplyDateRangeRules<T>(
        this AbstractValidator<T> validator,
        Expression<Func<T, DateTimeOffset?>> from,
        Expression<Func<T, DateTimeOffset?>> to,
        ILocalizer localizer
    )
    {
        validator.RuleFor(from).InsideTheCalendar(localizer).WithName(localizer["PropertyName.From"]);
        validator.RuleFor(to).InsideTheCalendar(localizer).WithName(localizer["PropertyName.To"]);

        var fromOf = from.Compile();
        var toOf = to.Compile();

        validator
            .RuleFor(to)
            .GreaterThanOrEqualTo(from)
            .When(x => fromOf(x).HasValue && toOf(x).HasValue)
            .WithName(localizer["PropertyName.To"]);
    }
}
