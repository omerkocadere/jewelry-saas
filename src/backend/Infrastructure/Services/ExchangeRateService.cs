using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Internal result type for operational validity determination.
/// </summary>
internal record ValidationDecision(
    bool IsValid,
    decimal? BestPrice,
    Provider PreferredProvider,
    bool FallbackMode,
    string? RejectionReason
);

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
        var historicalAverage = await GetHistoricalAverageAsync(currencyCode, historicalCutoff);

        // Evaluate provider statuses
        var haremStatus = EvaluateProviderStatus(haremRate, freshnessThreshold, historicalAverage);
        var altinkaynakStatus = EvaluateProviderStatus(altinkaynakRate, freshnessThreshold, historicalAverage);

#pragma warning disable CA1873 // Avoid potentially expensive logging
        logger.LogDebug(
            "Provider Status - Harem: {HaremStatus} ({HaremPrice}), Altinkaynak: {AltinStatus} ({AltinPrice})",
            haremStatus,
            haremRate?.BuyingPrice,
            altinkaynakStatus,
            altinkaynakRate?.BuyingPrice
        );
#pragma warning restore CA1873 // Avoid potentially expensive logging

        // Calculate cross-provider metrics
        decimal? priceDifference = null;
        bool providersAgree = false;

        if (haremRate is not null && altinkaynakRate is not null)
        {
            priceDifference = Math.Abs(haremRate.BuyingPrice - altinkaynakRate.BuyingPrice);
            providersAgree = priceDifference <= Options.MaxPriceDifferenceThreshold;
        }

        // Determine operational validity
        var decision = DetermineOperationalValidity(
            haremStatus,
            altinkaynakStatus,
            haremRate,
            altinkaynakRate,
            providersAgree,
            priceDifference
        );

        var result = new CurrencyValidationResult
        {
            HaremRate = haremRate,
            AltinkaynakRate = altinkaynakRate,
            HaremStatus = haremStatus,
            AltinkaynakStatus = altinkaynakStatus,
            IsValidForOperations = decision.IsValid,
            BestPrice = decision.BestPrice,
            PreferredProvider = decision.PreferredProvider,
            ProvidersAgree = providersAgree,
            PriceDifference = priceDifference,
            FallbackModeEnabled = decision.FallbackMode,
            RejectionReason = decision.RejectionReason,
        };

        if (!decision.IsValid)
        {
#pragma warning disable CA1873 // Avoid potentially expensive logging
            logger.LogWarning("Invalid for operations. Reason: {Reason}", decision.RejectionReason);
#pragma warning restore CA1873 // Avoid potentially expensive logging
        }

        return Result.Success(result);
    }

    public async Task<Result<decimal>> GetCurrentGoldRateAsync()
    {
        var result = await GetValidatedCurrencyRateAsync(CurrencyCode.XAU_TRY);

        if (result.IsFailure)
            return Result.Failure<decimal>(result.Error);

        if (!result.Value.IsValidForOperations || result.Value.BestPrice is null)
            return Result.Failure<decimal>(ExchangeRateErrors.RatesStale);

        return Result.Success(result.Value.BestPrice.Value);
    }

    private async Task<ExchangeRate?> GetLatestRateAsync(
        Provider provider,
        CurrencyCode currencyCode,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ExchangeRates.Where(r => r.Provider == provider && r.CurrencyCode == currencyCode)
            .OrderByDescending(r => r.QueryDate)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<decimal?> GetHistoricalAverageAsync(CurrencyCode currencyCode, DateTimeOffset cutoffTime) =>
        await dbContext
            .ExchangeRates.Where(r => r.CurrencyCode == currencyCode && r.QueryDate >= cutoffTime)
            .AverageAsync(r => (decimal?)r.BuyingPrice);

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

        if (historicalAverage.HasValue && historicalAverage.Value > 0)
        {
            var deviation = Math.Abs(rate.BuyingPrice - historicalAverage.Value) / historicalAverage.Value * 100;

            if (deviation > Options.MaxDeviationPercentage)
            {
#pragma warning disable CA1873 // Avoid potentially expensive logging
                logger.LogWarning(
                    "Anomaly in {Provider}: Current={Current}, Historical={Historical}, Deviation={Deviation:F1}%",
                    rate.Provider,
                    rate.BuyingPrice,
                    historicalAverage.Value,
                    deviation
                );
#pragma warning restore CA1873 // Avoid potentially expensive logging
                return ProviderStatus.Anomalous;
            }
        }

        return ProviderStatus.Valid;
    }

    /// <summary>
    /// Determines if data can be used for operations based on Harem-centric logic.
    /// CRITICAL: If both providers are valid but disagree on price, REJECT (suspicious).
    /// </summary>
    private ValidationDecision DetermineOperationalValidity(
        ProviderStatus haremStatus,
        ProviderStatus altinkaynakStatus,
        ExchangeRate? haremRate,
        ExchangeRate? altinkaynakRate,
        bool providersAgree,
        decimal? priceDifference
    )
    {
        // Harem valid → check cross-validation with Altinkaynak
        if (haremStatus == ProviderStatus.Valid)
        {
            // Both valid but price difference too high → SUSPICIOUS, reject
            if (altinkaynakStatus == ProviderStatus.Valid && !providersAgree)
            {
                logger.LogError(
                    "Price disagreement detected! Harem: {HaremPrice} ₺, Altınkaynak: {AltınPrice} ₺, Diff: {Diff:F2} ₺ (Threshold: {Threshold} ₺)",
                    haremRate!.BuyingPrice,
                    altinkaynakRate!.BuyingPrice,
                    priceDifference,
                    Options.MaxPriceDifferenceThreshold
                );

                return new ValidationDecision(
                    IsValid: false,
                    BestPrice: null,
                    PreferredProvider: Provider.None,
                    FallbackMode: false,
                    RejectionReason: $"Fiyat farkı çok yüksek. Harem: {haremRate.BuyingPrice:F2} ₺, Altınkaynak: {altinkaynakRate.BuyingPrice:F2} ₺, Fark: {priceDifference:F2} ₺)"
                );
            }

            // Harem valid + (Altınkaynak yok VEYA agree) → use Harem
            logger.LogDebug("Using Harem (valid, cross-validated)");
            return new ValidationDecision(
                IsValid: true,
                BestPrice: haremRate!.BuyingPrice,
                PreferredProvider: Provider.Harem,
                FallbackMode: false,
                RejectionReason: null
            );
        }

        // Harem invalid BUT Altinkaynak valid + fallback enabled → use Altinkaynak
        if (altinkaynakStatus == ProviderStatus.Valid && Options.UseFallbackProvider)
        {
#pragma warning disable CA1873 // Avoid potentially expensive logging
            logger.LogWarning("Using Altinkaynak as fallback (Harem: {HaremStatus})", haremStatus);
#pragma warning restore CA1873 // Avoid potentially expensive logging
            return new ValidationDecision(
                IsValid: true,
                BestPrice: altinkaynakRate!.BuyingPrice,
                PreferredProvider: Provider.Altinkaynak,
                FallbackMode: true,
                RejectionReason: null
            );
        }

        // No valid provider
        var reason = GenerateRejectionReason(haremStatus, altinkaynakStatus, haremRate, altinkaynakRate);
#pragma warning disable CA1873 // Avoid potentially expensive logging
        logger.LogError("No valid rate. Reason: {Reason}", reason);
#pragma warning restore CA1873 // Avoid potentially expensive logging
        return new ValidationDecision(
            IsValid: false,
            BestPrice: null,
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

        string GetStatusText(ProviderStatus status) =>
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
            return $"Her iki kaynak da güncel değil. Harem: {FormatTimeAgo(haremRate?.RateDate)}, Altınkaynak: {FormatTimeAgo(altinkaynakRate?.RateDate)}";

        // Harem problems + fallback disabled
        if (!Options.UseFallbackProvider)
        {
            if (haremStatus == ProviderStatus.Missing)
                return "Harem veri göndermiyor, fallback kapalı";

            if (haremStatus == ProviderStatus.Stale)
                return $"Harem güncel değil ({FormatTimeAgo(haremRate?.RateDate)}), fallback kapalı";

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

/// <summary>
/// Configuration options for ExchangeRateService validation thresholds.
/// These values can be modified at runtime via appsettings.json.
/// Changes take effect immediately (no restart required) thanks to IOptionsSnapshot.
/// </summary>
public class ExchangeRateOptions
{
    /// <summary>
    /// Configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "ExchangeRate";

    /// <summary>
    /// Maximum allowed price difference between Harem and AltinKaynak sources (in TRY).
    /// Default: 20 TL
    /// </summary>
    public int MaxPriceDifferenceThreshold { get; set; } = 20;

    /// <summary>
    /// Maximum allowed deviation from historical average (percentage).
    /// If a single source deviates more than this from recent average, it's considered anomalous.
    /// Default: 5%
    /// </summary>
    public int MaxDeviationPercentage { get; set; } = 5;

    /// <summary>
    /// Maximum age of rate data in minutes before it's considered stale.
    /// Default: 15 minutes
    /// </summary>
    public int MaxStaleMinutes { get; set; } = 15;

    /// <summary>
    /// Time window for calculating historical average (in hours).
    /// Default: 1 hour
    /// </summary>
    public int HistoricalAverageHours { get; set; } = 1;

    /// <summary>
    /// Whether to use AltinKaynak as fallback when Harem is unavailable.
    /// If false, system will return error when Harem is down (stricter validation).
    /// If true, system will use AltinKaynak when Harem is unavailable (more resilient).
    /// Default: true (allow fallback)
    /// </summary>
    public bool UseFallbackProvider { get; set; } = true;
}
