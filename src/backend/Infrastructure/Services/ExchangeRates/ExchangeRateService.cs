using System.Collections.Frozen;
using System.Diagnostics;
using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Application.ExchangeRates.GetStatus;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Exchange rate service with two operating modes:
/// <list type="bullet">
///   <item>
///     <b>Product pricing path</b> (<see cref="GetMetalRatesAsync"/>, <see cref="GetFiatConversionRatesAsync"/>):
///     One DB query per request loads the most recent rates into a request-scoped snapshot
///     (capped at <c>SnapshotRowsPerPair</c> rows per provider/currency pair).
///     Anomaly detection runs in-memory against the preloaded baseline.
///     Harem-first; Altinkaynak as opt-in fallback.
///   </item>
///   <item>
///     <b>Status check path</b> (<see cref="GetRateStatusAsync"/>):
///     Reuses the same snapshot — no extra DB queries. Providers absent from the snapshot
///     (no data within <see cref="ExchangeRateOptions.AnomalyWindowMinutes"/>) are Missing.
///   </item>
/// </list>
/// </summary>
public class ExchangeRateService(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ExchangeRateService> logger,
    IOptions<ExchangeRateOptions> options
) : IExchangeRateService
{
    private sealed record ValidationDecision(
        bool IsValid,
        decimal? Price,
        Provider PreferredProvider,
        bool FallbackMode,
        string? RejectionReason
    );

    /// <summary>Latest rate within the freshness window plus an in-memory anomaly baseline.</summary>
    private sealed record RateSnapshot(ExchangeRate Latest, decimal? AnomalyBaseline);

    private ExchangeRateOptions Options => options.Value;

    // Loaded once per request by GetOrLoadSnapshotAsync. Null until first access.
    // No locking needed — DbContext is not thread-safe, so concurrent access to this Scoped
    // service instance is already prevented at the infrastructure level.
    private FrozenDictionary<(Provider, CurrencyCode), RateSnapshot>? _snapshot;

    // -------------------------------------------------------------------------
    // Public API — Product pricing path (most frequent: product list, display widgets)
    // -------------------------------------------------------------------------

    public async Task<MetalRatesResult> GetMetalRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        // Harem-first, anomaly-checked via in-memory baseline, no extra DB queries.
        var goldRate = await GetPreferredRateAsync(CurrencyCode.XAU_TRY, cancellationToken);
        var silverRate = await GetPreferredRateAsync(CurrencyCode.XAG_TRY, cancellationToken);

        var rates = new Dictionary<CurrencyCode, RateInfo>(3)
        {
            [CurrencyCode.XAU_TRY] = new(goldRate?.BuyingPrice, goldRate?.Provider),
            [CurrencyCode.XAG_TRY] = new(silverRate?.BuyingPrice, silverRate?.Provider),
        };

        if (currency != DisplayCurrency.TRY)
        {
            var fiatCode = MapToFiatCurrencyCode(currency);
            var fiatRate = await GetPreferredRateAsync(fiatCode, cancellationToken);
            rates[fiatCode] = new(fiatRate?.SellingPrice, fiatRate?.Provider);
        }

        return new MetalRatesResult(rates);
    }

    public async Task<IReadOnlyDictionary<DisplayCurrency, decimal?>> GetFiatConversionRatesAsync(
        IEnumerable<DisplayCurrency> currencies,
        CancellationToken cancellationToken = default
    )
    {
        var result = new Dictionary<DisplayCurrency, decimal?>();
        foreach (var currency in currencies.Distinct())
        {
            if (currency == DisplayCurrency.TRY)
            {
                result[currency] = 1.0m;
                continue;
            }

            var rate = await GetPreferredRateAsync(MapToFiatCurrencyCode(currency), cancellationToken);
            result[currency] = rate?.SellingPrice;
        }
        return result;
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
        var haremEntry = snapshot.GetValueOrDefault((Provider.Harem, currencyCode));
        var altinkaynakEntry = snapshot.GetValueOrDefault((Provider.Altinkaynak, currencyCode));

        var haremRate = haremEntry?.Latest;
        var altinkaynakRate = altinkaynakEntry?.Latest;

        var haremStatus = EvaluateProviderStatus(haremRate, haremEntry?.AnomalyBaseline);
        var altinkaynakStatus = EvaluateProviderStatus(altinkaynakRate, altinkaynakEntry?.AnomalyBaseline);

        var decision = DetermineOperationalValidity(haremStatus, altinkaynakStatus, haremRate, altinkaynakRate);

        if (!decision.IsValid)
            logger.LogError(
                "Exchange rate invalid for {CurrencyCode}. Reason: {Reason}",
                currencyCode,
                decision.RejectionReason
            );

        return Result.Success(
            new RateItem
            {
                Price = decision.Price,
                IsValid = decision.IsValid,
                IsFallback = decision.FallbackMode,
                Provider = decision.PreferredProvider == Provider.None ? null : decision.PreferredProvider.ToString(),
                RejectionReason = decision.RejectionReason,
                Harem = new ProviderInfo
                {
                    Rate = haremRate,
                    Status = haremStatus,
                    DeviationPercent = ComputeDeviation(haremRate, haremEntry?.AnomalyBaseline),
                },
                Altinkaynak = new ProviderInfo
                {
                    Rate = altinkaynakRate,
                    Status = altinkaynakStatus,
                    DeviationPercent = ComputeDeviation(altinkaynakRate, altinkaynakEntry?.AnomalyBaseline),
                },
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
            var entry = snapshot.GetValueOrDefault((provider, currencyCode));
            if (entry is null)
                return null;
            return EvaluateProviderStatus(entry.Latest, entry.AnomalyBaseline) == ProviderStatus.Valid
                ? entry.Latest
                : null;
        }

        return TryGetValid(Provider.Harem) ?? (Options.UseFallbackProvider ? TryGetValid(Provider.Altinkaynak) : null);
    }

    /// <summary>
    /// Loads all exchange rate rows within <see cref="ExchangeRateOptions.AnomalyWindowMinutes"/> in a
    /// single batch query and caches the result for the lifetime of the request (Scoped service).
    /// For each <c>(Provider, CurrencyCode)</c> pair the snapshot stores:
    /// <list type="bullet">
    ///   <item><b>Latest</b> — the most recently recorded rate in the window.</item>
    ///   <item><b>AnomalyBaseline</b> — average buying price of all rows in the window excluding
    ///     the latest rate; <c>null</c> when only one row exists in the window (e.g. just after
    ///     startup or a brief gap).</item>
    /// </list>
    /// Providers absent from this snapshot have no data within <see cref="ExchangeRateOptions.AnomalyWindowMinutes"/>
    /// and are reported as <see cref="ProviderStatus.Missing"/>.
    /// </summary>
    private async Task<FrozenDictionary<(Provider, CurrencyCode), RateSnapshot>> GetOrLoadSnapshotAsync(
        CancellationToken cancellationToken
    )
    {
        if (_snapshot is not null)
            return _snapshot;

        var cutoff = timeProvider.GetUtcNow().AddMinutes(-Options.AnomalyWindowMinutes);

        // Cap rows per (Provider, CurrencyCode) pair so that a large AnomalyWindowMinutes
        // value never results in thousands of rows per request. 30 rows is statistically more
        // than enough for a stable deviation baseline (at 1 row/sec that's 30 seconds of history).
        // ThenByDescending(Id) provides a deterministic tie-breaker when two rows share the same
        // QueryDate (e.g. duplicate inserts or coarse timestamp resolution).
        //
        // EF Core cannot translate GroupBy().SelectMany(g => g.Take(N)) to SQL (top-N-per-group).
        // Use ROW_NUMBER() OVER (PARTITION BY ...) via FromSql — the correct SQL Server pattern.
        // {cutoff} is parameterized by EF Core's FormattableString handling (@p0); no injection risk.
        // 30 is inlined as a SQL literal (not a parameter) so the query optimizer sees a constant.
        // [ExchangeRates] matches the EF convention name; ExchangeRateConfiguration has no explicit
        // .ToTable() schema prefix — update here if that ever changes.
        var rows = await dbContext
            .ExchangeRates.FromSql(
                $"""
                SELECT [Id], [Provider], [CurrencyCode], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate]
                FROM (
                    SELECT [Id], [Provider], [CurrencyCode], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate],
                        ROW_NUMBER() OVER (PARTITION BY [Provider], [CurrencyCode] ORDER BY [QueryDate] DESC, [Id] DESC) AS [_rn]
                    FROM [ExchangeRates]
                    WHERE [QueryDate] >= {cutoff}
                ) AS [ranked]
                WHERE [_rn] <= 30
                """
            )
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        _snapshot = rows.GroupBy(r => (r.Provider, r.CurrencyCode))
            .ToFrozenDictionary(
                g => g.Key,
                g =>
                {
                    // Use (QueryDate, Id) for deterministic latest selection; Id is unique so
                    // ties on QueryDate are broken by insertion order.
                    var latest = g.MaxBy(r => (r.QueryDate, r.Id))!;
                    // Exclude exactly the selected latest row by Id (unique per row). This avoids
                    // including peer rows that share the same QueryDate from the baseline average.
                    var baseline = g.Where(r => r.Id != latest.Id && r.BuyingPrice > 0)
                        .Average(r => (decimal?)r.BuyingPrice);
                    return new RateSnapshot(latest, baseline);
                }
            );

        return _snapshot;
    }

    /// <summary>
    /// Evaluates provider status: Missing → Anomalous → Valid.
    /// All entries in the snapshot are fresh by construction (loaded within
    /// <see cref="ExchangeRateOptions.AnomalyWindowMinutes"/>); a provider with no snapshot
    /// entry is reported as <see cref="ProviderStatus.Missing"/>.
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
                logger.LogWarning(
                    "Anomaly detected for {Provider}/{CurrencyCode}: Current={Current}, Baseline={Baseline}, Deviation={Deviation:F1}%",
                    rate.Provider,
                    rate.CurrencyCode,
                    rate.BuyingPrice,
                    avg,
                    deviation
                );
                return ProviderStatus.Anomalous;
            }
        }

        return ProviderStatus.Valid;
    }

    /// <summary>
    /// Maps a <see cref="DisplayCurrency"/> to its corresponding fiat <see cref="CurrencyCode"/>.
    /// Throws <see cref="UnreachableException"/> for unsupported values — add a new case here
    /// when a new display currency is introduced.
    /// </summary>
    private static CurrencyCode MapToFiatCurrencyCode(DisplayCurrency currency) =>
        currency switch
        {
            DisplayCurrency.USD => CurrencyCode.USD_TRY,
            DisplayCurrency.EUR => CurrencyCode.EUR_TRY,
            _ => throw new UnreachableException($"Unexpected DisplayCurrency value: {currency}"),
        };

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
            logger.LogWarning("Using Altinkaynak as fallback (Harem: {HaremStatus})", haremStatus);
            return new ValidationDecision(true, altinkaynakRate!.BuyingPrice, Provider.Altinkaynak, true, null);
        }

        // No valid provider — caller (ValidateExchangeRateAsync) logs the error with full context
        var reason = GenerateRejectionReason(haremStatus, altinkaynakStatus);
        return new ValidationDecision(false, null, Provider.None, false, reason);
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
}
