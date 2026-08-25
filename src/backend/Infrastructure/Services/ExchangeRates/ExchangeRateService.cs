using System.Collections.Frozen;
using System.Diagnostics;
using KuyumSmart.Application.ExchangeRates.GetStatus;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using Microsoft.Extensions.Caching.Hybrid;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Exchange rate service with two operating modes:
/// <list type="bullet">
///   <item>
///     <b>Product pricing path</b> (<see cref="GetMetalRatesAsync"/>, <see cref="GetConversionRatesAsync"/>):
///     One DB query per request loads the <see cref="ExchangeRateOptions.SnapshotRowsPerPair"/> most-recent
///     rows per provider/currency pair into a request-scoped snapshot. Anomaly detection runs in-memory
///     against the preloaded baseline. Harem-first; Altinkaynak as opt-in fallback.
///   </item>
///   <item>
///     <b>Status check path</b> (<see cref="GetRateStatusAsync"/>):
///     Reuses the same snapshot — no extra DB queries. Providers whose latest row is older than
///     <see cref="ExchangeRateOptions.AnomalyWindowMinutes"/> are reported as Missing.
///   </item>
/// </list>
/// </summary>
public partial class ExchangeRateService(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ExchangeRateService> logger,
    IOptionsSnapshot<ExchangeRateOptions> options,
    HybridCache hybridCache
) : IExchangeRateService
{
    private sealed record ValidationDecision(
        bool IsValid,
        decimal? Price,
        Provider? PreferredProvider,
        bool FallbackMode,
        string? RejectionReason
    );

    /// <summary>Latest rate within the freshness window plus an in-memory anomaly baseline.</summary>
    private sealed record RateSnapshot(ExchangeRate Latest, decimal? AnomalyBaseline);

    private ExchangeRateOptions Options => options.Value;

    private const string SnapshotCacheKey = "exchange-rate-snapshot";

    // Loaded once per request by GetOrLoadSnapshotAsync. Null until first access.
    // No locking needed — DbContext is not thread-safe, so concurrent access to this Scoped
    // service instance is already prevented at the infrastructure level.
    private FrozenDictionary<string, RateSnapshot>? _snapshot;

    // HybridCache serializes the snapshot via System.Text.Json; ValueTuple keys are not
    // supported as JSON property names, so we encode (Provider, CurrencyCode) as "<p>_<c>".
    private static string SnapshotKey(Provider provider, CurrencyCode code) => $"{(int)provider}_{(int)code}";

    // -------------------------------------------------------------------------
    // Public API — Product pricing path (most frequent: product list, display widgets)
    // -------------------------------------------------------------------------

    public async Task<MetalRatesResult> GetMetalRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        var goldCode = MapToMetalCurrencyCode(MetalType.Gold, currency);
        var silverCode = MapToMetalCurrencyCode(MetalType.Silver, currency);

        var goldRate = await GetPreferredRateAsync(goldCode, cancellationToken);
        var silverRate = await GetPreferredRateAsync(silverCode, cancellationToken);

        return new MetalRatesResult(
            goldRate is not null ? new MetalRate(goldRate.BuyingPrice, goldRate.Provider) : null,
            silverRate is not null ? new MetalRate(silverRate.BuyingPrice, silverRate.Provider) : null
        );
    }

    public async Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetConversionRatesAsync(
        DisplayCurrency target,
        CancellationToken cancellationToken = default
    )
    {
        var result = new Dictionary<DisplayCurrency, decimal?>(3);
        DisplayCurrency[] sources = [DisplayCurrency.TRY, DisplayCurrency.USD, DisplayCurrency.EUR];
        foreach (var source in sources)
        {
            if (source == target)
            {
                result[source] = 1.0m;
                continue;
            }

            result[source] = await GetConversionFactorAsync(source, target, cancellationToken);
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<Quote?> GetQuoteAsync(CurrencyCode symbol, CancellationToken cancellationToken = default)
    {
        // Same snapshot, same freshness window, same Harem-first preference as every other read. The
        // only thing this adds is handing back both sides instead of one.
        var rate = await GetPreferredRateAsync(symbol, cancellationToken);

        return rate is null ? null : new Quote(rate.BuyingPrice, rate.SellingPrice, rate.Provider, rate.QueryDate);
    }

    /// <inheritdoc />
    public async Task<MetalRate?> GetMetalGramRateAsync(
        SettlementUnit metalUnit,
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        if (!metalUnit.IsMetal())
            throw new ArgumentException($"{metalUnit} is money, not a weight unit.", nameof(metalUnit));

        // Straight off GetMetalRatesAsync so this and product pricing can never drift onto different
        // instruments: both read HAS_ALTIN/GUMUS_TL for the requested currency, never a bar quote.
        var metals = await GetMetalRatesAsync(currency, cancellationToken);

        return metalUnit == SettlementUnit.PureSilverGram ? metals.Silver : metals.Gold;
    }

    // -------------------------------------------------------------------------
    // Public API — Status check path (admin health dashboard)
    // -------------------------------------------------------------------------

    public async Task<Result<RateItem>> GetRateStatusAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken = default
    )
    {
        var snapshot = await GetOrLoadSnapshotAsync(cancellationToken);
        var haremEntry = snapshot.GetValueOrDefault(SnapshotKey(Provider.Harem, currencyCode));
        var altinkaynakEntry = snapshot.GetValueOrDefault(SnapshotKey(Provider.Altinkaynak, currencyCode));

        var haremRate = haremEntry?.Latest;
        var altinkaynakRate = altinkaynakEntry?.Latest;

        var haremStatus = EvaluateProviderStatus(haremRate, haremEntry?.AnomalyBaseline);
        var altinkaynakStatus = EvaluateProviderStatus(altinkaynakRate, altinkaynakEntry?.AnomalyBaseline);

        var decision = DetermineOperationalValidity(haremStatus, altinkaynakStatus, haremRate, altinkaynakRate);

        if (!decision.IsValid)
        {
            if (s_secondaryCurrencyCodes.Contains(currencyCode))
                LogExchangeRateInvalidWarning(currencyCode, decision.RejectionReason ?? string.Empty);
            else
                LogExchangeRateInvalid(currencyCode, decision.RejectionReason ?? string.Empty);
        }

        return Result.Success(
            new RateItem
            {
                Price = decision.Price,
                IsFallback = decision.FallbackMode,
                Provider = decision.PreferredProvider?.ToString(),
                RejectionReason = decision.RejectionReason,
                Harem = new ProviderInfo(
                    haremRate,
                    haremStatus,
                    ComputeDeviation(haremRate, haremEntry?.AnomalyBaseline)
                ),
                Altinkaynak = new ProviderInfo(
                    altinkaynakRate,
                    altinkaynakStatus,
                    ComputeDeviation(altinkaynakRate, altinkaynakEntry?.AnomalyBaseline)
                ),
            }
        );
    }

    private static decimal DeviationPercent(decimal price, decimal baseline) =>
        Math.Round(Math.Abs(price - baseline) / baseline * 100, 1);

    private static decimal? ComputeDeviation(ExchangeRate? rate, decimal? anomalyBaseline) =>
        rate is { BuyingPrice: > 0 } && anomalyBaseline is decimal avg and > 0
            ? DeviationPercent(rate.BuyingPrice, avg)
            : null;

    // -------------------------------------------------------------------------
    // Private Methods
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns the preferred (Harem-first) valid rate for <paramref name="currencyCode"/> from the request-scoped snapshot.
    /// Harem is primary; Altinkaynak is used as fallback when <see cref="ExchangeRateOptions.UseFallbackProvider"/> is true.
    /// Anomaly detection runs in-memory using the precomputed <see cref="RateSnapshot.AnomalyBaseline"/>.
    /// </summary>
    private async Task<ExchangeRate?> GetPreferredRateAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken
    )
    {
        var snapshot = await GetOrLoadSnapshotAsync(cancellationToken);

        ExchangeRate? TryGetValid(Provider provider)
        {
            var entry = snapshot.GetValueOrDefault(SnapshotKey(provider, currencyCode));
            if (entry is null)
                return null;
            return EvaluateProviderStatus(entry.Latest, entry.AnomalyBaseline) == ProviderStatus.Valid
                ? entry.Latest
                : null;
        }

        return TryGetValid(Provider.Harem) ?? (Options.UseFallbackProvider ? TryGetValid(Provider.Altinkaynak) : null);
    }

    /// <summary>
    /// Returns the rate snapshot, loading it if needed.
    /// <para>
    /// Caching is two-layered:
    /// </para>
    /// <list type="number">
    ///   <item><b>Per-request (_snapshot field):</b> After the first call within a Scoped lifetime
    ///     subsequent calls return immediately without touching HybridCache.</item>
    ///   <item><b>Process-wide (HybridCache):</b> All requests that arrive within
    ///     <see cref="ExchangeRateOptions.SnapshotCacheTtlSeconds"/> share one DB query.
    ///     HybridCache also prevents stampedes — only one factory executes on concurrent misses.</item>
    /// </list>
    /// For each (Provider, CurrencyCode) pair the snapshot stores:
    /// <list type="bullet">
    ///   <item><b>Latest</b> — the most recently queried rate within <see cref="ExchangeRateOptions.AnomalyWindowMinutes"/>.</item>
    ///   <item><b>AnomalyBaseline</b> — average buying price of the other window rows;
    ///     <c>null</c> when only one row exists (e.g. just after startup).</item>
    /// </list>
    /// </summary>
    private async Task<FrozenDictionary<string, RateSnapshot>> GetOrLoadSnapshotAsync(
        CancellationToken cancellationToken
    )
    {
        if (_snapshot is not null)
            return _snapshot;

        // Read options once; the snapshot factory also reads them so that a hot-reload mid-flight
        // uses the same values that were current when this request started.
        var snapshotOptions = Options;
        var entryOptions = new HybridCacheEntryOptions
        {
            Expiration = TimeSpan.FromSeconds(snapshotOptions.SnapshotCacheTtlSeconds),
        };

        // HybridCache serializes via STJ; FrozenDictionary cannot be deserialized because it
        // is read-only (STJ needs new() + Add()). Store as Dictionary, convert after retrieval.
        var dict = await hybridCache.GetOrCreateAsync(
            SnapshotCacheKey,
            async ct => await BuildSnapshotAsync(snapshotOptions, ct),
            entryOptions,
            cancellationToken: cancellationToken
        );

        _snapshot = dict.ToFrozenDictionary();
        return _snapshot;
    }

    /// <summary>
    /// Executes the bounded DB query and projects rows into the immutable snapshot dictionary.
    /// Called by <see cref="HybridCache"/> only on a cache miss (first request in each TTL window).
    /// </summary>
    private async ValueTask<Dictionary<string, RateSnapshot>> BuildSnapshotAsync(
        ExchangeRateOptions snapshotOptions,
        CancellationToken cancellationToken
    )
    {
        var cutoff = timeProvider.GetUtcNow().AddMinutes(-snapshotOptions.AnomalyWindowMinutes);
        var n = snapshotOptions.SnapshotRowsPerPair;

        // Top-N-per-group via ROW_NUMBER() OVER (PARTITION BY Provider, CurrencyCode).
        // EF Core cannot translate GroupBy().Take(N) to SQL — raw SQL is required.
        // {cutoff} and {n} are interpolated as DbParameters by FromSql's FormattableString
        // handling (@p0, @p1) — no injection risk.
        // WHERE [QueryDate] >= {cutoff} keeps the scan bounded: without it the ranked subquery
        // would read the full [ExchangeRates] history as the table grows.
        // The composite index IX_ExchangeRates_Provider_CurrencyCode_QueryDate covers the
        // PARTITION sort key and the range predicate, enabling efficient per-partition seeks.
        // [ExchangeRates] matches the EF convention table name; update here if ToTable() changes.
        //
        // EVERY mapped property of ExchangeRate must appear in both SELECT lists. FromSql materializes
        // the entity, so a property missing from the projection throws "The required column 'X' was not
        // present" — and the catch above turns that into every rate reading as Missing, which looks
        // exactly like a dead feed rather than a query bug. Adding a column to the entity means adding
        // it here too.
        //
        // The CurrencyCode filter is not an optimisation; it is what keeps this table's contents from
        // being able to take the whole feed down. The rows are written by a SQL job outside this
        // codebase, so a symbol can appear here that our enum has never heard of. Materialising one
        // throws "Cannot convert string value 'X' … to any value in the mapped 'CurrencyCode' enum",
        // and because that happens while building the shared snapshot it fails EVERY rate read at
        // once — silver, dollars, coins, not merely the unknown row. Filtering in SQL means an unknown
        // code is simply not loaded, which is all we could have done with it anyway.
        var known = Enum.GetNames<CurrencyCode>();

        var rows = await dbContext
            .ExchangeRates.FromSql(
                $"""
                SELECT [Id], [Provider], [CurrencyCode], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate], [SourceSymbol]
                FROM (
                    SELECT [Id], [Provider], [CurrencyCode], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate], [SourceSymbol],
                        ROW_NUMBER() OVER (PARTITION BY [Provider], [CurrencyCode] ORDER BY [QueryDate] DESC, [Id] DESC) AS [_rn]
                    FROM [ExchangeRates]
                    WHERE [QueryDate] >= {cutoff}
                      AND [CurrencyCode] IN (SELECT [value] FROM STRING_SPLIT({string.Join(',', known)}, ','))
                ) AS [ranked]
                WHERE [_rn] <= {n}
                """
            )
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return rows.GroupBy(r => (r.Provider, r.CurrencyCode))
            .ToDictionary(
                g => SnapshotKey(g.Key.Provider, g.Key.CurrencyCode),
                g =>
                {
                    // Use (QueryDate, Id) for deterministic latest selection; Id is unique so
                    // ties on QueryDate are broken by insertion order.
                    var latest = g.MaxBy(r => (r.QueryDate, r.Id))!;
                    // All rows from SQL are already within AnomalyWindowMinutes by the WHERE cutoff;
                    // no redundant date re-filter needed. Exclude only the latest row from baseline.
                    var baseline = g.Where(r => r.Id != latest.Id && r.BuyingPrice > 0)
                        .Average(r => (decimal?)r.BuyingPrice);
                    return new RateSnapshot(latest, baseline);
                }
            );
    }

    /// <summary>
    /// Evaluates provider status: Missing → Anomalous → Valid.
    /// A <c>null</c> rate means the provider had no rows within <see cref="ExchangeRateOptions.AnomalyWindowMinutes"/>.
    /// <para>
    /// Freshness is enforced by the SQL <c>WHERE [QueryDate] &gt;= {cutoff}</c> in
    /// <see cref="BuildSnapshotAsync"/>: every row that enters the snapshot is guaranteed to be
    /// within the anomaly window at build time. A secondary clock re-check here would cause
    /// false-Missing responses when a provider sends new data while an older snapshot is still
    /// cached — the new row exists in the DB but the in-memory snapshot holds the previous
    /// (now near-expiry) row, making the check fire incorrectly. With
    /// <see cref="ExchangeRateOptions.SnapshotCacheTtlSeconds"/> defaulting to 5 s the
    /// maximum staleness window is already negligible.
    /// </para>
    /// </summary>
    private ProviderStatus EvaluateProviderStatus(ExchangeRate? rate, decimal? anomalyBaseline)
    {
        if (rate is null)
            return ProviderStatus.Missing;

        // Both prices must be positive — the service uses BuyingPrice for metals and SellingPrice
        // for fiat conversions. A feed that zeroes either leg while keeping the other plausible
        // would otherwise pass validation and silently corrupt downstream price calculations.
        if (rate.BuyingPrice <= 0 || rate.SellingPrice <= 0)
            return ProviderStatus.Anomalous;

        if (anomalyBaseline is decimal avg and > 0)
        {
            var deviation = DeviationPercent(rate.BuyingPrice, avg);

            if (deviation > Options.MaxDeviationPercentage)
            {
                LogAnomalyDetected(rate.Provider, rate.CurrencyCode, rate.BuyingPrice, avg, deviation);
                return ProviderStatus.Anomalous;
            }
        }

        return ProviderStatus.Valid;
    }

    /// <summary>
    /// Maps a <see cref="MetalType"/> + <see cref="DisplayCurrency"/> to the corresponding
    /// direct metal <see cref="CurrencyCode"/> (e.g. Gold + USD → HAS_USD).
    /// </summary>
    private static CurrencyCode MapToMetalCurrencyCode(MetalType metal, DisplayCurrency currency) =>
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
    /// Resolves the direct cross-rate pair and direction for a fiat conversion.
    /// Returns the <see cref="CurrencyCode"/> and whether to invert (divide instead of multiply).
    /// </summary>
    private static (CurrencyCode Code, bool Invert) ResolveCrossPair(DisplayCurrency from, DisplayCurrency to) =>
        (from, to) switch
        {
            // USD_TRY: 1 USD = X TRY — multiply to go USD→TRY, divide for TRY→USD
            (DisplayCurrency.USD, DisplayCurrency.TRY) => (CurrencyCode.USD_TRY, false),
            (DisplayCurrency.TRY, DisplayCurrency.USD) => (CurrencyCode.USD_TRY, true),

            // EUR_TRY: 1 EUR = X TRY — multiply to go EUR→TRY, divide for TRY→EUR
            (DisplayCurrency.EUR, DisplayCurrency.TRY) => (CurrencyCode.EUR_TRY, false),
            (DisplayCurrency.TRY, DisplayCurrency.EUR) => (CurrencyCode.EUR_TRY, true),

            // EUR_USD: 1 EUR = X USD — multiply to go EUR→USD, divide for USD→EUR
            (DisplayCurrency.EUR, DisplayCurrency.USD) => (CurrencyCode.EUR_USD, false),
            (DisplayCurrency.USD, DisplayCurrency.EUR) => (CurrencyCode.EUR_USD, true),

            _ => throw new UnreachableException($"No cross-rate for {from} → {to}"),
        };

    /// <summary>
    /// Returns the conversion multiplier from <paramref name="from"/> to <paramref name="to"/>.
    /// Uses the direct cross-rate pair (e.g. EUR_USD for EUR→USD).
    /// </summary>
    private async Task<decimal?> GetConversionFactorAsync(
        DisplayCurrency from,
        DisplayCurrency to,
        CancellationToken cancellationToken
    )
    {
        var (code, invert) = ResolveCrossPair(from, to);
        var rate = await GetPreferredRateAsync(code, cancellationToken);
        var sellingPrice = rate?.SellingPrice;

        if (sellingPrice is null or 0)
            return null;

        return invert ? 1 / sellingPrice.Value : sellingPrice.Value;
    }

    /// <summary>
    /// Determines if data can be used for operations based on Harem-centric logic.
    /// Harem is the primary source: Valid Harem → always use it, no cross-provider rejection.
    /// </summary>
    private ValidationDecision DetermineOperationalValidity(
        ProviderStatus haremStatus,
        ProviderStatus altinkaynakStatus,
        ExchangeRate? haremRate,
        ExchangeRate? altinkaynakRate
    )
    {
        // Harem valid → use it directly. Altinkaynak is a fallback, not a veto.
        if (haremStatus == ProviderStatus.Valid)
            return new ValidationDecision(true, haremRate!.BuyingPrice, Provider.Harem, false, null);

        // Harem invalid BUT Altinkaynak valid + fallback enabled → use Altinkaynak
        if (altinkaynakStatus == ProviderStatus.Valid && Options.UseFallbackProvider)
        {
            LogUsingFallbackProvider(haremStatus);
            return new ValidationDecision(true, altinkaynakRate!.BuyingPrice, Provider.Altinkaynak, true, null);
        }

        // No valid provider — caller (ValidateExchangeRateAsync) logs the error with full context
        var reason = GenerateRejectionReason(haremStatus, altinkaynakStatus);
        return new ValidationDecision(false, null, null, false, reason);
    }

    /// <summary>
    /// Generates a Turkish error message describing why no provider is usable.
    /// </summary>
    private string GenerateRejectionReason(ProviderStatus haremStatus, ProviderStatus altinkaynakStatus)
    {
        static string GetStatusText(ProviderStatus status) =>
            status switch
            {
                ProviderStatus.Missing => "veri yok",
                ProviderStatus.Anomalous => "anomali",
                ProviderStatus.Valid => "geçerli",
                _ => throw new UnreachableException($"Unexpected ProviderStatus: {status}"),
            };

        // Both missing
        if (haremStatus == ProviderStatus.Missing && altinkaynakStatus == ProviderStatus.Missing)
            return "Her iki kaynaktan da veri alınamıyor";

        // Harem problems + fallback disabled
        if (!Options.UseFallbackProvider)
        {
            if (haremStatus == ProviderStatus.Missing)
                return "Harem veri göndermiyor, fallback kapalı";

            if (haremStatus == ProviderStatus.Anomalous)
                return "Harem anomali tespit edildi, fallback kapalı";
        }

        // Both anomalous
        if (haremStatus == ProviderStatus.Anomalous && altinkaynakStatus == ProviderStatus.Anomalous)
            return "Her iki kaynak da anomali gösteriyor";

        // Generic fallback
        return $"Harem {GetStatusText(haremStatus)}, Altinkaynak {GetStatusText(altinkaynakStatus)}";
    }

    // Currency codes that are secondary/optional — invalid state is expected during off-hours
    // and should not trigger an Error alert.
    //
    // Every coin is on this list. A missing coin quote does not stop the counter: the seller types a
    // price, which is the designed path and not an incident. Paging someone at 3am for a sarrafiye
    // nobody is trading at 3am is how an Error log stops being read.
    private static readonly FrozenSet<CurrencyCode> s_secondaryCurrencyCodes = FrozenSet.ToFrozenSet([
        CurrencyCode.HAS_USD,
        CurrencyCode.HAS_EUR,
        CurrencyCode.XAG_USD,
        CurrencyCode.XAG_EUR,
        CurrencyCode.EUR_USD,
        CurrencyCode.CEYREK_ESKI,
        CurrencyCode.CEYREK_YENI,
        CurrencyCode.YARIM_ESKI,
        CurrencyCode.YARIM_YENI,
        CurrencyCode.TAM_ESKI,
        CurrencyCode.TAM_YENI,
        CurrencyCode.ATA_ESKI,
        CurrencyCode.ATA_YENI,
        CurrencyCode.GREMSE_ESKI,
        CurrencyCode.GREMSE_YENI,
        CurrencyCode.ATA5_ESKI,
        CurrencyCode.ATA5_YENI,
    ]);

    [LoggerMessage(LogLevel.Error, "Exchange rate invalid for {CurrencyCode}. Reason: {Reason}")]
    private partial void LogExchangeRateInvalid(CurrencyCode currencyCode, string reason);

    [LoggerMessage(LogLevel.Warning, "Exchange rate invalid (secondary pair) for {CurrencyCode}. Reason: {Reason}")]
    private partial void LogExchangeRateInvalidWarning(CurrencyCode currencyCode, string reason);

    [LoggerMessage(
        LogLevel.Warning,
        "Anomaly detected for {Provider}/{CurrencyCode}: Current={Current}, Baseline={Baseline}, Deviation={Deviation:F1}%"
    )]
    private partial void LogAnomalyDetected(
        Provider provider,
        CurrencyCode currencyCode,
        decimal current,
        decimal baseline,
        decimal deviation
    );

    [LoggerMessage(LogLevel.Warning, "Using Altinkaynak as fallback (Harem: {HaremStatus})")]
    private partial void LogUsingFallbackProvider(ProviderStatus haremStatus);
}
