using System.Diagnostics;
using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>
/// Exchange rate validation service with multi-provider cross-validation.
///
/// HAREM-CENTRIC ARCHITECTURE:
/// - Harem: PRIMARY trusted source
/// - Altinkaynak: Cross-validation + optional fallback (controlled by UseFallbackProvider)
///
/// ALWAYS RETURNS RAW DATA: Even when validation fails, raw data from both providers
/// is returned for dashboard display. Consumers check IsValidForOperations flag.
/// </summary>
public class ExchangeRateService(
    IApplicationDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<ExchangeRateService> logger,
    IOptionsSnapshot<ExchangeRateOptions> options
) : IExchangeRateService
{
    /// <summary>Internal result type for operational validity determination.</summary>
    private sealed record ValidationDecision(
        bool IsValid,
        decimal? Price,
        Provider PreferredProvider,
        bool FallbackMode,
        string? RejectionReason
    );

    private ExchangeRateOptions Options => options.Value;

    public async Task<Result<CurrencyValidationResult>> GetValidatedCurrencyRateAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken = default
    )
    {
        var now = timeProvider.GetUtcNow();
        var freshnessThreshold = now.AddMinutes(-Options.MaxStaleMinutes);
        var historicalCutoff = now.AddHours(-Options.HistoricalAverageHours);

        // Fetch raw data from both providers
        var haremRate = await GetLatestRateAsync(Provider.Harem, currencyCode, cancellationToken);
        var altinkaynakRate = await GetLatestRateAsync(Provider.Altinkaynak, currencyCode, cancellationToken);

        // Historical average baseline: each provider is evaluated against its OWN history
        // (self-consistency check — "is this rate consistent with my own recent past?").
        //
        // Harem is the primary source. When Harem is fresh it is always used directly;
        // Altinkaynak is strictly a fallback (used only when Harem is unavailable).
        // Therefore:
        //   - Harem history:      fetch when Harem rate is fresh (anomaly check needed to trust it).
        //   - Altinkaynak history: fetch ONLY when Harem is NOT fresh — i.e., the fallback path.
        //     When Harem is healthy, Altinkaynak's status never drives the operational decision,
        //     so its history would be unused and is an unnecessary DB round-trip.
        //
        // priceDifference is still calculated below for dashboard telemetry but does NOT block
        // operations when Harem is valid — an Altinkaynak glitch should not reject good Harem data.
        bool haremIsFresh = haremRate is not null && haremRate.QueryDate >= freshnessThreshold;
        bool altinkaynakIsFresh = altinkaynakRate is not null && altinkaynakRate.QueryDate >= freshnessThreshold;

        decimal? haremHistoricalAvg = haremIsFresh
            ? await GetHistoricalAverageAsync(Provider.Harem, currencyCode, historicalCutoff, cancellationToken)
            : null;

        // Only needed in the fallback scenario — skip in the common Harem-healthy path.
        decimal? altinkaynakHistoricalAvg =
            altinkaynakIsFresh && !haremIsFresh
                ? await GetHistoricalAverageAsync(
                    Provider.Altinkaynak,
                    currencyCode,
                    historicalCutoff,
                    cancellationToken
                )
                : null;

        // Evaluate provider statuses
        var haremStatus = EvaluateProviderStatus(haremRate, freshnessThreshold, haremHistoricalAvg);
        var altinkaynakStatus = EvaluateProviderStatus(altinkaynakRate, freshnessThreshold, altinkaynakHistoricalAvg);

        logger.LogDebug(
            "Provider Status - Harem: {HaremStatus} ({HaremPrice}), Altinkaynak: {AltinStatus} ({AltinPrice})",
            haremStatus,
            haremRate?.BuyingPrice,
            altinkaynakStatus,
            altinkaynakRate?.BuyingPrice
        );

        // Cross-provider price comparison.
        // C# null-lifted comparison: null <= threshold → false, which correctly means "don't agree" when a provider is missing.
        decimal? priceDifference =
            haremRate is not null && altinkaynakRate is not null
                ? Math.Abs(haremRate.BuyingPrice - altinkaynakRate.BuyingPrice)
                : null;
        bool providersAgree = priceDifference <= Options.MaxPriceDifferenceThreshold;

        // Determine operational validity
        var decision = DetermineOperationalValidity(haremStatus, altinkaynakStatus, haremRate, altinkaynakRate);

        var result = new CurrencyValidationResult
        {
            HaremRate = haremRate,
            AltinkaynakRate = altinkaynakRate,
            HaremStatus = haremStatus,
            AltinkaynakStatus = altinkaynakStatus,
            IsValidForOperations = decision.IsValid,
            Price = decision.Price,
            PreferredProvider = decision.PreferredProvider,
            ProvidersAgree = providersAgree,
            PriceDifference = priceDifference,
            FallbackModeEnabled = decision.FallbackMode,
            RejectionReason = decision.RejectionReason,
        };

        if (!decision.IsValid)
        {
            logger.LogWarning("Invalid for operations. Reason: {Reason}", decision.RejectionReason);
        }

        return Result.Success(result);
    }

    public async Task<DisplayRatesResult> GetDisplayRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        // Phase 1 — infrastructure: did the DB/provider call succeed at all?
        var goldValidation = await GetValidatedCurrencyRateAsync(CurrencyCode.XAU_TRY, cancellationToken);
        var silverValidation = await GetValidatedCurrencyRateAsync(CurrencyCode.XAG_TRY, cancellationToken);

        // Phase 2 — business validity: IsValidForOperations=false means providers disagree, stale, or anomaly.
        var metalRates = new Dictionary<MetalType, Result<decimal>>
        {
            [MetalType.Gold] = ToMetalRate(goldValidation),
            [MetalType.Silver] = ToMetalRate(silverValidation),
        };

        if (currency == DisplayCurrency.TRY)
            return new DisplayRatesResult(metalRates, FiatRate: null);

        var currencyResult = await GetCurrencyRateAsync(MapToFiatCurrencyCode(currency), cancellationToken);
        return new DisplayRatesResult(metalRates, FiatRate: currencyResult.IsSuccess ? currencyResult.Value : null);
    }

    public async Task<Dictionary<DisplayCurrency, decimal?>> GetFiatTryRatesAsync(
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

            var rateResult = await GetCurrencyRateAsync(MapToFiatCurrencyCode(currency), cancellationToken);
            result[currency] = rateResult.IsSuccess ? rateResult.Value : null;
        }
        return result;
    }

    private async Task<Result<decimal>> GetCurrencyRateAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken = default
    )
    {
        var freshnessThreshold = timeProvider.GetUtcNow().AddMinutes(-Options.MaxStaleMinutes);

        var haremRate = await GetLatestRateAsync(Provider.Harem, currencyCode, cancellationToken);
        if (haremRate is not null && haremRate.QueryDate >= freshnessThreshold)
            return Result.Success(haremRate.SellingPrice);

        if (!Options.UseFallbackProvider)
            return Result.Failure<decimal>(ExchangeRateErrors.CurrencyRateNotFound(currencyCode));

        var fallbackRate = await GetLatestRateAsync(Provider.Altinkaynak, currencyCode, cancellationToken);
        return fallbackRate is not null && fallbackRate.QueryDate >= freshnessThreshold
            ? Result.Success(fallbackRate.SellingPrice)
            : Result.Failure<decimal>(ExchangeRateErrors.CurrencyRateNotFound(currencyCode));
    }

    /// <summary>
    /// Converts a validated <see cref="CurrencyValidationResult"/> wrapper to a scalar
    /// <see cref="Result{T}"/> rate value. Extracts the validated buying price when
    /// <see cref="CurrencyValidationResult.IsValidForOperations"/> is true, otherwise returns
    /// <see cref="ExchangeRateErrors.InvalidData"/>.
    /// </summary>
    private static Result<decimal> ToMetalRate(Result<CurrencyValidationResult> validation)
    {
        if (validation.IsFailure)
            return Result.Failure<decimal>(validation.Error);

        if (validation.Value is { IsValidForOperations: true, Price: decimal price })
            return Result.Success(price);

        return Result.Failure<decimal>(ExchangeRateErrors.InvalidData);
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

    private async Task<ExchangeRate?> GetLatestRateAsync(
        Provider provider,
        CurrencyCode currencyCode,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ExchangeRates.AsNoTracking()
            .Where(r => r.Provider == provider && r.CurrencyCode == currencyCode)
            .OrderByDescending(r => r.QueryDate)
            .FirstOrDefaultAsync(cancellationToken);

    /// <param name="provider">Provider whose history to aggregate. Each provider is evaluated against
    /// its own history (self-consistency check). Call once per provider whose rate is not null.</param>
    private async Task<decimal?> GetHistoricalAverageAsync(
        Provider provider,
        CurrencyCode currencyCode,
        DateTimeOffset cutoffTime,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ExchangeRates.AsNoTracking()
            .Where(r =>
                r.Provider == provider
                && r.CurrencyCode == currencyCode
                && r.QueryDate >= cutoffTime
                && r.BuyingPrice > 0
            )
            .AverageAsync(r => (decimal?)r.BuyingPrice, cancellationToken);

    /// <summary>
    /// Evaluates provider status: Missing → Stale → Anomalous → Valid
    /// </summary>
    private ProviderStatus EvaluateProviderStatus(
        ExchangeRate? rate,
        DateTimeOffset freshnessThreshold,
        decimal? historicalAverage
    )
    {
        if (rate is null)
            return ProviderStatus.Missing;

        if (rate.QueryDate < freshnessThreshold)
            return ProviderStatus.Stale;

        if (historicalAverage is decimal avg and > 0)
        {
            var deviation = Math.Abs(rate.BuyingPrice - avg) / avg * 100;

            if (deviation > Options.MaxDeviationPercentage)
            {
                logger.LogWarning(
                    "Anomaly in {Provider}: Current={Current}, Historical={Historical}, Deviation={Deviation:F1}%",
                    rate.Provider,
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
    /// Determines if data can be used for operations based on Harem-centric logic.
    /// Harem is the primary source: Valid Harem → always use it, no cross-provider rejection.
    /// priceDifference is tracked in the result for dashboard telemetry only.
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
        {
            logger.LogDebug("Using Harem (valid)");
            return new ValidationDecision(
                IsValid: true,
                Price: haremRate!.BuyingPrice,
                PreferredProvider: Provider.Harem,
                FallbackMode: false,
                RejectionReason: null
            );
        }

        // Harem invalid BUT Altinkaynak valid + fallback enabled → use Altinkaynak
        if (altinkaynakStatus == ProviderStatus.Valid && Options.UseFallbackProvider)
        {
            logger.LogWarning("Using Altinkaynak as fallback (Harem: {HaremStatus})", haremStatus);
            return new ValidationDecision(
                IsValid: true,
                Price: altinkaynakRate!.BuyingPrice,
                PreferredProvider: Provider.Altinkaynak,
                FallbackMode: true,
                RejectionReason: null
            );
        }

        // No valid provider
        var reason = GenerateRejectionReason(haremStatus, altinkaynakStatus, haremRate, altinkaynakRate);
        logger.LogError("No valid rate. Reason: {Reason}", reason);
        return new ValidationDecision(
            IsValid: false,
            Price: null,
            PreferredProvider: Provider.None,
            FallbackMode: false,
            RejectionReason: reason
        );
    }

    /// <summary>
    /// Generates Turkish error message based on provider statuses.
    /// </summary>
    private string GenerateRejectionReason(
        ProviderStatus haremStatus,
        ProviderStatus altinkaynakStatus,
        ExchangeRate? haremRate,
        ExchangeRate? altinkaynakRate
    )
    {
        var now = timeProvider.GetUtcNow();

        string FormatTimeAgo(DateTimeOffset? date)
        {
            if (date is null)
                return "hiç veri yok";

            var diff = now - date.Value;

            if (diff.TotalMinutes < 60)
                return $"{(int)diff.TotalMinutes} dakika önce";

            if (diff.TotalHours < 24)
                return $"{(int)diff.TotalHours} saat önce";

            return $"{(int)diff.TotalDays} gün önce";
        }

        static string GetStatusText(ProviderStatus status) =>
            status switch
            {
                ProviderStatus.Missing => "veri yok",
                ProviderStatus.Stale => "eski veri",
                ProviderStatus.Anomalous => "anomali",
                _ => "geçersiz",
            };

        // Both missing
        if (haremStatus == ProviderStatus.Missing && altinkaynakStatus == ProviderStatus.Missing)
            return "Her iki kaynaktan da veri alınamıyor";

        // Both stale
        if (haremStatus == ProviderStatus.Stale && altinkaynakStatus == ProviderStatus.Stale)
            return $"Her iki kaynak da güncel değil. Harem: {FormatTimeAgo(haremRate?.QueryDate)}, Altınkaynak: {FormatTimeAgo(altinkaynakRate?.QueryDate)}";

        // Harem problems + fallback disabled
        if (!Options.UseFallbackProvider)
        {
            if (haremStatus == ProviderStatus.Missing)
                return "Harem veri göndermiyor, fallback kapalı";

            if (haremStatus == ProviderStatus.Stale)
                return $"Harem güncel değil ({FormatTimeAgo(haremRate?.QueryDate)}), fallback kapalı";

            if (haremStatus == ProviderStatus.Anomalous)
                return $"Harem anomali tespit edildi, fallback kapalı";
        }

        // Both anomalous
        if (haremStatus == ProviderStatus.Anomalous && altinkaynakStatus == ProviderStatus.Anomalous)
            return "Her iki kaynak da anomali gösteriyor";

        // Generic fallback
        return $"Harem {GetStatusText(haremStatus)}, Altinkaynak {GetStatusText(altinkaynakStatus)}";
    }
}
