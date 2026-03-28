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

public class GetExchangeRateStatusQueryHandler(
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
                .Tenants.AsNoTracking()
                .Where(t => t.Id == currentUser.TenantId.Value)
                .Select(t => (DisplayCurrency?)t.PreferredCurrency)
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
                    Gold = Mask(gold) with { Pair = $"XAU/{displayCurrency}" },
                    Silver = Mask(silver) with { Pair = $"XAG/{displayCurrency}" },
                    Fiat1 = Mask(fiat1.Apply(await FetchAsync(fiat1.DbPair), displayCurrency)),
                    Fiat2 = Mask(fiat2.Apply(await FetchAsync(fiat2.DbPair), displayCurrency)),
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
            logger.LogError(ex, "Exchange rate status check failed");
            return Result.Success(
                new ExchangeRateStatusDto
                {
                    Status = HealthStatus.Unhealthy,
                    Timestamp = now,
                    Gold = RateItem.Unavailable with { Pair = $"XAU/{displayCurrency}" },
                    Silver = RateItem.Unavailable with { Pair = $"XAG/{displayCurrency}" },
                    Fiat1 = RateItem.Unavailable with { Pair = $"{fiat1.Counter}/{displayCurrency}" },
                    Fiat2 = RateItem.Unavailable with { Pair = $"{fiat2.Counter}/{displayCurrency}" },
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
            (MetalType.Gold, DisplayCurrency.TRY) => CurrencyCode.XAU_TRY,
            (MetalType.Gold, DisplayCurrency.USD) => CurrencyCode.XAU_USD,
            (MetalType.Gold, DisplayCurrency.EUR) => CurrencyCode.XAU_EUR,
            (MetalType.Silver, DisplayCurrency.TRY) => CurrencyCode.XAG_TRY,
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
    /// Inversion rules:
    ///   USD_TRY = "1 USD = X TRY" — direct for TRY tenants, inverted for USD tenants.
    ///   EUR_TRY = "1 EUR = X TRY" — direct for TRY tenants, inverted for EUR tenants.
    ///   EUR_USD = "1 EUR = X USD" — direct for USD tenants, inverted for EUR tenants.
    /// </summary>
    private static (FiatRate First, FiatRate Second) FiatRates(DisplayCurrency display) =>
        display switch
        {
            DisplayCurrency.TRY => (
                new(DisplayCurrency.USD, CurrencyCode.USD_TRY, Invert: false),
                new(DisplayCurrency.EUR, CurrencyCode.EUR_TRY, Invert: false)
            ),
            DisplayCurrency.USD => (
                new(DisplayCurrency.TRY, CurrencyCode.USD_TRY, Invert: false),
                new(DisplayCurrency.EUR, CurrencyCode.EUR_USD, Invert: false)
            ),
            DisplayCurrency.EUR => (
                new(DisplayCurrency.TRY, CurrencyCode.EUR_TRY, Invert: false),
                new(DisplayCurrency.USD, CurrencyCode.EUR_USD, Invert: false)
            ),
            _ => throw new UnreachableException($"No fiat rates for {display}"),
        };

    /// <summary>
    /// Configuration for one fiat cross-rate.
    /// <para><see cref="Counter"/> — the currency shown as the base in the rate bar (left side of pair label).</para>
    /// <para><see cref="DbPair"/> — the CurrencyCode as stored in the database (named BASE_QUOTE).</para>
    /// <para>
    /// <see cref="Invert"/> — DB pairs are stored as "1 BASE = X QUOTE". Set true when the tenant's
    /// display currency is the BASE of the DB pair, because you need to flip the fraction to get
    /// "1 Counter = X Display". Examples:
    /// <list type="bullet">
    ///   <item>USD_TRY stores "1 USD = X TRY". TRY tenant wants USD/TRY → USD is BASE → false.</item>
    ///   <item>USD_TRY stores "1 USD = X TRY". USD tenant wants TRY/USD → must flip → true.</item>
    ///   <item>EUR_USD stores "1 EUR = X USD". USD tenant wants EUR/USD → EUR is BASE → false.</item>
    ///   <item>EUR_USD stores "1 EUR = X USD". EUR tenant wants USD/EUR → must flip → true.</item>
    /// </list>
    /// </para>
    /// </summary>
    private readonly record struct FiatRate(DisplayCurrency Counter, CurrencyCode DbPair, bool Invert)
    {
        /// <summary>Stamps <see cref="RateItem.Pair"/> and applies inversion when needed.</summary>
        public RateItem Apply(RateItem item, DisplayCurrency display) =>
            item with
            {
                Pair = $"{Counter}/{display}",
                Price = Invert && item.Price is > 0 ? Math.Round(1 / item.Price.Value, 6) : item.Price,
            };
    }
}
