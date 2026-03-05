using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Extensions used across product query handlers: querying, filtering, and rate retrieval.
/// </summary>
public static partial class ProductQueryExtensions
{
    /// <summary>
    /// Returns the tenant's preferred display currency.
    /// Falls back to TRY when tenantId is null (e.g. SuperAdmin, anonymous/public access).
    /// </summary>
    public static ValueTask<DisplayCurrency> GetDisplayCurrencyAsync(
        this IApplicationDbContext context,
        int? tenantId,
        CancellationToken cancellationToken
    )
    {
        if (tenantId is null)
            return ValueTask.FromResult(DisplayCurrency.TRY);

        return new ValueTask<DisplayCurrency>(
            context
                .Tenants.AsNoTracking()
                .Where(t => t.Id == tenantId.Value)
                .Select(t => t.PreferredCurrency)
                .FirstOrDefaultAsync(cancellationToken)
        );
    }

    /// <summary>
    /// Fetches gold and fiat rates for display price calculation.
    /// Logs an error and returns a null gold rate when the service is unavailable.
    /// </summary>
    public static async Task<(decimal? GoldRate, decimal? CurrencyRate)> GetRatesForDisplayAsync(
        this IExchangeRateService exchangeRateService,
        DisplayCurrency currency,
        ILogger logger,
        CancellationToken cancellationToken
    )
    {
        var (goldResult, currencyRate) = await exchangeRateService.GetDisplayRatesAsync(currency, cancellationToken);
        decimal? goldRate = goldResult.IsSuccess ? goldResult.Value : null;

        if (goldRate is null)
            LogGoldRateRetrievalFailed(logger, currency);

        return (goldRate, currencyRate);
    }

    public static IQueryable<Product> ExcludeTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State != ProductState.Deleted);

    public static IQueryable<Product> OnlyTrashed(this IQueryable<Product> query) =>
        query.Where(p => p.State == ProductState.Deleted);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to retrieve gold exchange rate. Currency: {Currency}")]
    private static partial void LogGoldRateRetrievalFailed(ILogger logger, DisplayCurrency currency);
}
