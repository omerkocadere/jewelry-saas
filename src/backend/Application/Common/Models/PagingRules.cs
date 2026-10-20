namespace KuyumSmart.Application.Common.Models;

/// <summary>The paging rules every list query that validates its paging shares.</summary>
/// <remarks>
/// One copy, bound to <see cref="QueryParamsBase.MaxPageSize"/>. Written per validator they drifted: the
/// product list accepted 100 while the base served 50, so a page came back shorter than the one asked
/// for with nothing saying why.
/// </remarks>
internal static class PagingRules
{
    public static void ApplyPagingRules<T>(this AbstractValidator<T> validator, ILocalizer localizer)
        where T : QueryParamsBase
    {
        validator
            .RuleFor(x => x.PageNumber)
            .GreaterThan(0)
            .When(x => x.PageNumber.HasValue)
            .WithMessage(localizer["Validation.PageNumber.Invalid"])
            .WithName(localizer["PropertyName.PageNumber"]);

        // The base caps a larger size silently; saying so here is kinder than a page that is shorter than
        // the one asked for.
        validator
            .RuleFor(x => x.PageSize)
            .InclusiveBetween(1, QueryParamsBase.MaxPageSize)
            .When(x => x.PageSize.HasValue)
            .WithMessage(localizer.Format("Validation.PageSize.Range", 1, QueryParamsBase.MaxPageSize))
            .WithName(localizer["PropertyName.PageSize"]);
    }

    /// <summary>
    /// The search box: a term no longer than <paramref name="maxLength"/>, the width of the column it is matched
    /// against — a longer one could match nothing.
    /// </summary>
    public static void ApplySearchTermRule<T>(this AbstractValidator<T> validator, int maxLength, ILocalizer localizer)
        where T : QueryParamsBase =>
        validator
            .RuleFor(x => x.SearchTerm)
            .MaximumLength(maxLength)
            .WithMessage(localizer.Format("Validation.SearchTerm.MaxLength", maxLength))
            .WithName(localizer["PropertyName.SearchTerm"]);
}
