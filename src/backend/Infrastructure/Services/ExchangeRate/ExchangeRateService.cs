using System.Diagnostics;
using KuyumSmart.Application.Admin.Health;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services;

/// <summary>
/// Internal result type for operational validity determination.
/// </summary>
internal record ValidationDecision(
    bool IsValid,
    decimal? Price,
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
        var historicalAverage = await GetHistoricalAverageAsync(currencyCode, historicalCutoff, cancellationToken);

        // Evaluate provider statuses
        var haremStatus = EvaluateProviderStatus(haremRate, freshnessThreshold, historicalAverage);
        var altinkaynakStatus = EvaluateProviderStatus(altinkaynakRate, freshnessThreshold, historicalAverage);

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

    public async Task<(Result<decimal> Gold, decimal? CurrencyRate)> GetDisplayRatesAsync(
        DisplayCurrency currency,
        CancellationToken cancellationToken = default
    )
    {
        // Phase 1 — infrastructure: did the DB/provider call succeed at all?
        var goldValidation = await GetValidatedCurrencyRateAsync(CurrencyCode.XAU_TRY, cancellationToken);

        // Phase 2 — business validity: IsValidForOperations=false means providers disagree, stale, or anomaly.
        Result<decimal> gold;
        if (goldValidation.IsFailure)
            gold = Result.Failure<decimal>(goldValidation.Error);
        else
            gold = goldValidation.Value is { IsValidForOperations: true, Price: decimal price }
                ? Result.Success(price)
                : Result.Failure<decimal>(ExchangeRateErrors.InvalidData);

        if (currency == DisplayCurrency.TRY)
            return (gold, null);

        var currencyCode = currency switch
        {
            DisplayCurrency.USD => CurrencyCode.USD_TRY,
            DisplayCurrency.EUR => CurrencyCode.EUR_TRY,
            _ => throw new UnreachableException($"Unexpected DisplayCurrency value: {currency}"),
        };
        var currencyResult = await GetCurrencyRateAsync(currencyCode, cancellationToken);
        return (gold, currencyResult.IsSuccess ? currencyResult.Value : null);
    }

    private async Task<Result<decimal>> GetCurrencyRateAsync(
        CurrencyCode currencyCode,
        CancellationToken cancellationToken = default
    )
    {
        var haremRate = await GetLatestRateAsync(Provider.Harem, currencyCode, cancellationToken);
        if (haremRate is not null)
            return Result.Success(haremRate.SellingPrice);

        if (!Options.UseFallbackProvider)
            return Result.Failure<decimal>(ExchangeRateErrors.CurrencyRateNotFound(currencyCode));

        var fallbackRate = await GetLatestRateAsync(Provider.Altinkaynak, currencyCode, cancellationToken);
        return fallbackRate is not null
            ? Result.Success(fallbackRate.SellingPrice)
            : Result.Failure<decimal>(ExchangeRateErrors.CurrencyRateNotFound(currencyCode));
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

    private async Task<decimal?> GetHistoricalAverageAsync(
        CurrencyCode currencyCode,
        DateTimeOffset cutoffTime,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .ExchangeRates.Where(r => r.CurrencyCode == currencyCode && r.QueryDate >= cutoffTime)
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
                    Price: null,
                    PreferredProvider: Provider.None,
                    FallbackMode: false,
                    RejectionReason: $"Fiyat farkı çok yüksek. Harem: {haremRate.BuyingPrice:F2} ₺, Altınkaynak: {altinkaynakRate.BuyingPrice:F2} ₺, Fark: {priceDifference:F2} ₺)"
                );
            }

            // Harem valid + (Altınkaynak yok VEYA agree) → use Harem
            logger.LogDebug("Using Harem (valid, cross-validated)");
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
