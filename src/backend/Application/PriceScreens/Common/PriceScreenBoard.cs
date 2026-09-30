using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>What one board shows, from the shop's prices — a TV's by its own settings, the app's by the shop's.</summary>
/// <remarks>
/// Pure: the prices were made by the counter's engine and cached per shop, the settings were read and
/// cached on their own. This only decides which of them a board draws, so it is tested without a
/// database and runs on every tick of every open board for nothing.
/// </remarks>
internal static class PriceScreenBoard
{
    /// <summary>A TV's board: the screen's chosen valuables, in the catalog's order.</summary>
    public static PriceScreenDto Compose(PriceScreenConfig config, ScreenQuotes quotes, string? logoUrl, DateTimeOffset now)
    {
        var visible = config.VisibleAssets.ToHashSet(StringComparer.Ordinal);

        return Draw(
            config.Shop,
            config.StoreName,
            config.Theme,
            config.Announcement,
            quotes with { Rows = [.. quotes.Rows.Where(row => visible.Contains(row.AssetKey))] },
            logoUrl,
            now
        );
    }

    /// <summary>
    /// The app's board, for the shop's own people: every line the counter prices, in the catalog's order —
    /// no screen chooses for it, and it stands in no one branch.
    /// </summary>
    public static PriceScreenDto ComposeShop(ShopBoardSettings shop, ScreenQuotes quotes, string? logoUrl, DateTimeOffset now) =>
        // The theme is a TV's; the app draws its board in the person's own light or dark.
        Draw(shop, storeName: null, PriceScreenTheme.Dark, announcement: null, quotes, logoUrl, now);

    /// <summary>The lines the shop's boards draw (<see cref="ShopBoardSettings.Draws"/>), with the board around them.</summary>
    private static PriceScreenDto Draw(
        ShopBoardSettings shop,
        string? storeName,
        PriceScreenTheme theme,
        string? announcement,
        ScreenQuotes quotes,
        string? logoUrl,
        DateTimeOffset now
    )
    {
        var rows = quotes.Rows.Where(shop.Draws).ToList();

        return new PriceScreenDto(
            shop.TenantName,
            storeName,
            logoUrl,
            theme,
            announcement,
            shop.QuoteCurrency,
            rows,
            quotes.AsOf,
            now
        );
    }
}
