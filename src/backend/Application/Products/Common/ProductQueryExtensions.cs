using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>Extensions used across product query handlers.</summary>
public static class ProductQueryExtensions
{
    private static readonly IReadOnlyDictionary<DisplayCurrency, decimal?> EmptyFiatTryRates =
        new Dictionary<DisplayCurrency, decimal?>();

    public static IQueryable<Product> ExcludeTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State != ProductState.Deleted);

    public static IQueryable<Product> OnlyTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State == ProductState.Deleted);

    /// <summary>
    /// Fetches fiat→TRY rates only for FixedCost products that need cross-currency conversion.
    /// Returns an empty dictionary for MetalRate products to skip the unnecessary service call.
    /// </summary>
    public static Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> FetchFixedCostFiatTryRatesAsync(
        PricingMode mode,
        DisplayCurrency? fixedCostCurrency,
        IExchangeRateService exchangeRateService,
        CancellationToken cancellationToken
    ) =>
        mode == PricingMode.FixedCost && fixedCostCurrency.HasValue
            ? exchangeRateService.GetFiatTryRatesAsync([fixedCostCurrency.Value], cancellationToken)
            : Task.FromResult(EmptyFiatTryRates);
}
