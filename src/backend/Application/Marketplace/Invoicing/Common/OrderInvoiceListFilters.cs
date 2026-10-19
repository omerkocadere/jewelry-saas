using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>What the two lists of orders' invoices — "Kesilemeyenler" and "İptal / İade" — share in how they are narrowed.</summary>
public static class OrderInvoiceListFilters
{
    /// <summary>The width of the column an order's number is kept in (<c>Invoices.SourceNumber</c>); a longer term matches nothing.</summary>
    public const int SearchMaxLength = 64;

    /// <summary>
    /// The invoices of orders whose number starts with <paramref name="search"/>; a blank term narrows nothing.
    /// </summary>
    /// <remarks>
    /// A prefix, not a substring: <c>LIKE 'term%'</c> is answered from the <c>(TenantId, SourceNumber)</c> index, where
    /// <c>'%term%'</c> would read the shop's every invoice on each keystroke. The term is trimmed and nothing more: an
    /// order's number is digits, so there are no Turkish marks to fold to the column's collation.
    /// </remarks>
    public static IQueryable<Invoice> WithNumberStartingWith(this IQueryable<Invoice> invoices, string? search)
    {
        var prefix = search?.Trim();
        return invoices.WhereIf(prefix, i => i.SourceNumber.StartsWith(prefix!));
    }

    /// <summary>The order-number search box: a term no longer than the number it is matched against.</summary>
    public static IRuleBuilderOptions<T, string?> OrderNumberSearch<T>(
        this IRuleBuilder<T, string?> rule,
        ILocalizer localizer
    ) =>
        rule.MaximumLength(SearchMaxLength)
            .WithMessage(localizer.Format("Validation.SearchTerm.MaxLength", SearchMaxLength))
            .WithName(localizer["PropertyName.SearchTerm"]);
}
