using System.Globalization;
using RateAgent.Models;

namespace RateAgent.Services.Common;

public static class RateParsingHelpers
{
    private static readonly CultureInfo TurkishCulture = new("tr-TR");
    private static readonly TimeSpan TurkeyOffset = TimeSpan.FromHours(3);

    public static bool TryParseDecimal(string? value, out decimal result)
    {
        result = 0;
        return !string.IsNullOrEmpty(value)
            && decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out result);
    }

    public static DateTimeOffset ParseTurkishDate(string? dateString)
    {
        if (string.IsNullOrEmpty(dateString))
            return DateTimeOffset.UtcNow;

        // API returns "06-12-2025 14:00:02" without timezone info
        // DateTime.TryParse only extracts date/time, we must manually add Turkey offset (+03:00)
        return DateTime.TryParse(dateString, TurkishCulture, DateTimeStyles.None, out var parsed)
            ? new DateTimeOffset(parsed, TurkeyOffset)
            : DateTimeOffset.UtcNow;
    }

    public static RateData CreateRateData(
        Provider provider,
        CurrencyCode currencyCode,
        decimal buyingPrice,
        decimal sellingPrice,
        DateTimeOffset rateDate
    ) =>
        new()
        {
            Provider = provider,
            CurrencyCode = currencyCode,
            BuyingPrice = buyingPrice,
            SellingPrice = sellingPrice,
            RateDate = rateDate,
            QueryDate = DateTimeOffset.Now, // Local time with timezone offset (e.g., +03:00 for Turkey)
        };
}
