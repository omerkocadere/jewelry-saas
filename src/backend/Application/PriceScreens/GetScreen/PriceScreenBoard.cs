using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.GetScreen;

/// <summary>What one screen shows, from its own settings and the shop's prices.</summary>
internal static class PriceScreenBoard
{
    /// <summary>
    /// The screen's chosen valuables, in the catalog's order — foreign notes only on a lira board and
    /// only once the shop has accepted the currency notice, and never the shop's own currency against
    /// itself.
    /// </summary>
    /// <remarks>
    /// Pure: the prices were made by the counter's engine and cached per shop, the settings were read
    /// and cached per screen. This only decides which of them this TV draws, so it is tested without a
    /// database and runs on every tick of every open screen for nothing.
    /// </remarks>
    public static PriceScreenDto Compose(PriceScreenConfig config, ScreenQuotes quotes, string? logoUrl, DateTimeOffset now)
    {
        var visible = config.VisibleAssets.ToHashSet(StringComparer.Ordinal);

        var rows = quotes
            .Rows.Where(row => visible.Contains(row.AssetKey))
            // Notes only on a lira board: the shop's spread on a note is against lira, and a dollar board's
            // euro row would be one conversion rate on both sides.
            .Where(row => row.Kind != ValuableKind.Cash || (config.ShowCurrencies && config.QuoteCurrency == DisplayCurrency.TRY))
            .Where(row => row.Kind != ValuableKind.Cash || row.Currency?.ToDisplayCurrency() != config.QuoteCurrency)
            .Select(row => new PriceScreenRowDto(
                row.AssetKey,
                row.Kind,
                row.Purity,
                row.Currency,
                row.CoinCode,
                row.Buy,
                row.Sell
            ))
            .ToList();

        return new PriceScreenDto(
            config.TenantName,
            config.StoreName,
            logoUrl,
            config.Theme,
            config.Announcement,
            config.QuoteCurrency,
            rows,
            quotes.AsOf,
            now
        );
    }
}
