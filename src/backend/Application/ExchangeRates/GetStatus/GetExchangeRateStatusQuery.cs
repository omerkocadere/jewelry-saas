using System.Diagnostics;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.ExchangeRates.GetStatus;

/// <summary>
/// One rate snapshot serving both the product-list status bar and the platform dashboard, in the
/// tenant's display currency via direct cross-rates — nothing is converted on the client.
/// </summary>
/// <remarks>
/// Per-feed detail is SuperAdmin-only. <c>ExchangeRateService</c> is request-scoped over a shared
/// snapshot, so the twenty-six instruments below cost one database read between them.
/// </remarks>
public record GetExchangeRateStatusQuery : IQuery<ExchangeRateStatusDto>;

public partial class GetExchangeRateStatusQueryHandler(
    IExchangeRateService exchangeRateService,
    ICurrentUser currentUser,
    IApplicationDbContext dbContext,
    ILocalizer localizer,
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

        var displayCurrency = await dbContext.GetPreferredCurrencyAsync(currentUser, cancellationToken);

        // Resolved once here — reused in both the happy path and the error fallback.
        var (fiat1, fiat2) = FiatRates(displayCurrency);

        try
        {
            var gold = await FetchAsync(RatePairs.ForMetal(MetalType.Gold, displayCurrency));
            var silver = await FetchAsync(RatePairs.ForMetal(MetalType.Silver, displayCurrency));

            // Gold-centric: it drives all jewelry pricing, so it is the primary health signal.
            var status = gold switch
            {
                { Price: null } => HealthStatus.Unhealthy,
                { IsFallback: true } => HealthStatus.Degraded,
                _ => HealthStatus.Healthy,
            };

            // Sequential, never Task.WhenAll: IExchangeRateService resolves through the scoped
            // IApplicationDbContext, which is not thread-safe. Today every one of these resolves from
            // the snapshot the two awaits above primed, so the fan-out bought nothing and cost 26 state
            // machines; the day one of them misses, twenty-six tasks would race one DbContext.
            List<RateItem> allRates = [];

            if (isSuperAdmin)
            {
                foreach (var code in Enum.GetValues<CurrencyCode>())
                    allRates.Add(await LabelledAsync(code));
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

            async Task<RateItem> LabelledAsync(CurrencyCode code) =>
                (await FetchAsync(code)) with
                {
                    Pair = PairLabel(code),
                };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The screen has to render something: a status page that 500s tells a shop nothing about
            // whether it can sell. Everything reads Unavailable, which is what a dead feed looks like
            // too — the log is where the difference lives.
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
                                .Select(code => RateItem.Unavailable with { Pair = PairLabel(code) }),
                        ]
                        : [],
                }
            );
        }

        async Task<RateItem> FetchAsync(CurrencyCode code) =>
            ToRateItem(await exchangeRateService.GetPairSnapshotAsync(code, cancellationToken));

        RateItem Mask(RateItem item) => isSuperAdmin ? item : item with { Providers = [] };
    }

    /// <summary>Projects a resolved snapshot into the shape the screens read.</summary>
    private RateItem ToRateItem(PairSnapshot snapshot) =>
        new()
        {
            Price = snapshot.ChosenRate?.BuyingPrice,
            IsFallback = snapshot.IsFallback,
            Provider = snapshot.Chosen?.ToString(),
            RejectionReason = snapshot.IsUnavailable ? Explain(snapshot) : null,
            Providers =
            [
                .. snapshot.Readings.Select(r => new ProviderReadingDto(
                    r.Provider,
                    r.Verdict.Status,
                    ProviderQuote.From(r.Rate),
                    r.Verdict.DeviationPercent
                )),
            ],
        };

    /// <summary>
    /// Why this instrument has no price, in the caller's language.
    /// </summary>
    /// <remarks>
    /// <b>Localized here, not where the decision was made.</b> The rule that rejected the rate is
    /// domain logic and has no business knowing what language anyone reads; this sentence is shown to
    /// a person and does. It used to be a Turkish literal built inside the rate service, which meant a
    /// German shop was told its gold price was missing in Turkish.
    /// </remarks>
    private string Explain(PairSnapshot snapshot)
    {
        var statuses = snapshot.Readings.Select(r => r.Verdict.Status).ToArray();

        if (Array.TrueForAll(statuses, s => s == ProviderStatus.Missing))
            return localizer["ExchangeRate.Rejection.NoData"];

        if (Array.TrueForAll(statuses, s => s == ProviderStatus.Anomalous))
            return localizer["ExchangeRate.Rejection.AllAnomalous"];

        // Mixed: name each feed and what it did, so an operator can tell "one source is wrong" from
        // "one source is silent" without opening the dashboard.
        return localizer.Format(
            "ExchangeRate.Rejection.Mixed",
            string.Join(
                ", ",
                snapshot.Readings.Select(r => $"{r.Provider} {localizer[$"ExchangeRate.Status.{r.Verdict.Status}"]}")
            )
        );
    }

    /// <summary>Turns an instrument's name into the market's BASE/QUOTE label.</summary>
    private static string PairLabel(CurrencyCode code) => code.ToString().Replace('_', '/');

    /// <summary>
    /// The two fiat cross-rates a tenant on <paramref name="display"/> watches.
    /// </summary>
    /// <remarks>
    /// Pair display (all use Invert:false — base/quote naming follows the stored pair name):
    ///   TRY tenant: USD/TRY + EUR/TRY · USD tenant: USD/TRY + EUR/USD · EUR tenant: EUR/TRY + EUR/USD
    /// </remarks>
    private static (FiatRate First, FiatRate Second) FiatRates(DisplayCurrency display) =>
        display switch
        {
            DisplayCurrency.TRY => (new(CurrencyCode.USD_TRY, Invert: false), new(CurrencyCode.EUR_TRY, Invert: false)),
            DisplayCurrency.USD => (new(CurrencyCode.USD_TRY, Invert: false), new(CurrencyCode.EUR_USD, Invert: false)),
            DisplayCurrency.EUR => (new(CurrencyCode.EUR_TRY, Invert: false), new(CurrencyCode.EUR_USD, Invert: false)),
            _ => throw new UnreachableException($"No fiat rates for {display}"),
        };

    /// <summary>
    /// Configuration for one fiat cross-rate.
    /// <para><see cref="DbPair"/> — the instrument as stored, named BASE_QUOTE.</para>
    /// <para>
    /// <see cref="Invert"/> — pairs are stored one way round ("1 BASE = X QUOTE"). Set true when the
    /// rate and the label both need flipping: USD_TRY Invert:true → TRY/USD.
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
