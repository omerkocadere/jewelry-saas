using System.Diagnostics;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.ExchangeRates.GetStatus;

/// <summary>
/// Returns a unified exchange rate snapshot for both the product-list status bar and the
/// SuperAdmin dashboard. Rates are returned in the tenant's display currency using direct
/// cross-rates — no client-side conversion needed.
///
/// Deviation fields and raw provider rates are only populated for SuperAdmin callers.
///
/// ExchangeRateService is request-scoped with a shared snapshot cache — the snapshot is
/// loaded once on the first GetRateStatusAsync call; subsequent calls are in-memory.
/// </summary>
public record GetExchangeRateStatusQuery : IQuery<ExchangeRateStatusDto>;

public partial class GetExchangeRateStatusQueryHandler(
    IExchangeRateService exchangeRateService,
    ICurrentUser currentUser,
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<GetExchangeRateStatusQueryHandler> logger
) : IQueryHandler<GetExchangeRateStatusQuery, ExchangeRateStatusDto>
{
    public async Task<Result<ExchangeRateStatusDto>> Handle(
        GetExchangeRateStatusQuery request,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var isSuperAdmin = currentUser.IsSuperAdmin;

        var displayCurrency = currentUser.TenantId.HasValue
            ? await dbContext
                .TenantSettings.AsNoTracking()
                .Where(s => s.TenantId == currentUser.TenantId.Value)
                .Select(s => (DisplayCurrency?)s.PreferredCurrency)
                .FirstOrDefaultAsync(cancellationToken)
                ?? DisplayCurrency.TRY
            : DisplayCurrency.TRY;

        // Resolved once here — reused in both the happy path and the error fallback.
        var (fiat1, fiat2) = FiatRates(displayCurrency);

        try
        {
            var gold = await FetchAsync(MetalCode(MetalType.Gold, displayCurrency));
            var silver = await FetchAsync(MetalCode(MetalType.Silver, displayCurrency));

            // Gold-centric health: gold drives all jewelry pricing so it is the primary signal.
            var status = gold switch
            {
                { Price: null } => HealthStatus.Unhealthy,
                { IsFallback: true } => HealthStatus.Degraded,
                _ => HealthStatus.Healthy,
            };

            RateItem Mask(RateItem item) =>
                isSuperAdmin ? item : item with { Harem = ProviderInfo.Empty, Altinkaynak = ProviderInfo.Empty };

            IReadOnlyList<RateItem> allRates = [];
            if (isSuperAdmin)
            {
                var list = new List<RateItem>(9);
                foreach (var code in Enum.GetValues<CurrencyCode>())
                    list.Add((await FetchAsync(code)) with { Pair = code.ToString().Replace('_', '/') });
                allRates = list;
            }

            return Result.Success(
                new ExchangeRateStatusDto
                {
                    Status = status,
                    Timestamp = now,
                    Gold = Mask(gold) with { Pair = $"HAS/{displayCurrency}" },
                    Silver = Mask(silver) with { Pair = $"XAG/{displayCurrency}" },
                    Fiat1 = Mask(fiat1.Apply(await FetchAsync(fiat1.DbPair))),
                    Fiat2 = Mask(fiat2.Apply(await FetchAsync(fiat2.DbPair))),
                    AllRates = allRates,
                }
            );
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogStatusCheckFailed(ex);
            return Result.Success(
                new ExchangeRateStatusDto
                {
                    Status = HealthStatus.Unhealthy,
                    Timestamp = now,
                    Gold = RateItem.Unavailable with { Pair = $"HAS/{displayCurrency}" },
                    Silver = RateItem.Unavailable with { Pair = $"XAG/{displayCurrency}" },
                    Fiat1 = RateItem.Unavailable with { Pair = fiat1.Pair },
                    Fiat2 = RateItem.Unavailable with { Pair = fiat2.Pair },
                    AllRates = isSuperAdmin
                        ?
                        [
                            .. Enum.GetValues<CurrencyCode>()
                                .Select(code => RateItem.Unavailable with { Pair = code.ToString().Replace('_', '/') }),
                        ]
                        : [],
                }
            );
        }

        async Task<RateItem> FetchAsync(CurrencyCode dbPair) =>
            (await exchangeRateService.GetRateStatusAsync(dbPair, cancellationToken)).Value;
    }

    /// <summary>Maps a metal type + display currency to the direct CurrencyCode pair.</summary>
    private static CurrencyCode MetalCode(MetalType metal, DisplayCurrency currency) =>
        (metal, currency) switch
        {
            (MetalType.Gold, DisplayCurrency.TRY) => CurrencyCode.HAS_ALTIN,
            (MetalType.Gold, DisplayCurrency.USD) => CurrencyCode.HAS_USD,
            (MetalType.Gold, DisplayCurrency.EUR) => CurrencyCode.HAS_EUR,
            (MetalType.Silver, DisplayCurrency.TRY) => CurrencyCode.GUMUS_TL,
            (MetalType.Silver, DisplayCurrency.USD) => CurrencyCode.XAG_USD,
            (MetalType.Silver, DisplayCurrency.EUR) => CurrencyCode.XAG_EUR,
            _ => throw new UnreachableException($"No metal rate for {metal}/{currency}"),
        };

    /// <summary>
    /// Returns the two fiat cross-rate configurations for the given display currency.
    ///
    /// Each <see cref="FiatRate"/> names the counter currency, the DB pair to fetch, and
    /// whether the stored rate must be reciprocated to get the counter/display direction.
    ///
    /// Pair display (all use Invert:false — base/quote naming follows the DB pair name):
    ///   TRY tenant: USD/TRY ("1 USD = X TRY") + EUR/TRY ("1 EUR = X TRY")
    ///   USD tenant: USD/TRY ("1 USD = X TRY") + EUR/USD ("1 EUR = X USD")
    ///   EUR tenant: EUR/TRY ("1 EUR = X TRY") + EUR/USD ("1 EUR = X USD")
    /// </summary>
    private static (FiatRate First, FiatRate Second) FiatRates(DisplayCurrency display) =>
        display switch
        {
            DisplayCurrency.TRY => (
                new(CurrencyCode.USD_TRY, Invert: false), // USD/TRY
                new(CurrencyCode.EUR_TRY, Invert: false) // EUR/TRY
            ),
            DisplayCurrency.USD => (
                new(CurrencyCode.USD_TRY, Invert: false), // USD/TRY
                new(CurrencyCode.EUR_USD, Invert: false) // EUR/USD
            ),
            DisplayCurrency.EUR => (
                new(CurrencyCode.EUR_TRY, Invert: false), // EUR/TRY
                new(CurrencyCode.EUR_USD, Invert: false) // EUR/USD
            ),
            _ => throw new UnreachableException($"No fiat rates for {display}"),
        };

    /// <summary>
    /// Configuration for one fiat cross-rate.
    /// <para><see cref="DbPair"/> — the CurrencyCode as stored in the database (named BASE_QUOTE).</para>
    /// <para>
    /// <see cref="Invert"/> — DB pairs are stored as "1 BASE = X QUOTE". Set true when the rate
    /// and pair label need to be flipped (divide price, reverse label). Examples:
    /// <list type="bullet">
    ///   <item>USD_TRY, Invert:false → USD/TRY (TRY tenant)</item>
    ///   <item>USD_TRY, Invert:true  → TRY/USD (USD tenant)</item>
    ///   <item>EUR_USD, Invert:false → EUR/USD (USD tenant)</item>
    ///   <item>EUR_USD, Invert:true  → USD/EUR (EUR tenant)</item>
    /// </list>
    /// </para>
    /// </summary>
    private readonly record struct FiatRate(CurrencyCode DbPair, bool Invert)
    {
        public string Pair
        {
            get
            {
                var parts = DbPair.ToString().Split('_');
                return Invert ? $"{parts[1]}/{parts[0]}" : $"{parts[0]}/{parts[1]}";
            }
        }

        /// <summary>Stamps <see cref="RateItem.Pair"/> and applies inversion when needed.</summary>
        public RateItem Apply(RateItem item) =>
            item with
            {
                Pair = Pair,
                Price = Invert && item.Price is > 0 ? Math.Round(1 / item.Price.Value, 6) : item.Price,
            };
    }

    [LoggerMessage(LogLevel.Error, "Exchange rate status check failed")]
    private partial void LogStatusCheckFailed(Exception exception);
}
