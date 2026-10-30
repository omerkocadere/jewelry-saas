using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.PriceScreens.Common;

/// <summary>What one board shows, from the tenant's prices — a TV's by its own settings, the app's by the tenant's.</summary>
/// <remarks>
/// Pure: the prices were made by the counter's engine and cached per tenant, the settings were read and
/// cached on their own. This only decides which of them a board draws, so it is tested without a
/// database and runs on every tick of every open board for nothing.
/// </remarks>
internal static class PriceScreenBoard
{
    /// <summary>A TV's board: the screen's chosen valuables, in the catalog's order.</summary>
    public static PriceScreenDto Compose(
        PriceScreenConfig config,
        ScreenQuotes quotes,
        string? logoUrl,
        DateTimeOffset now
    )
    {
        return Draw(
            config.Tenant,
            config.StoreName,
            config.Theme,
            config.Announcement,
            Pick(quotes, config.VisibleAssets),
            logoUrl,
            now
        );
    }

    /// <summary>
    /// The app's board, for the tenant's own people: <paramref name="lines"/> — what a new screen shows — in the
    /// catalog's order. No screen chooses for it, and it stands in no one branch.
    /// </summary>
    public static PriceScreenDto ComposeTenant(
        TenantBoardSettings tenant,
        ScreenQuotes quotes,
        IReadOnlyCollection<string> lines,
        string? logoUrl,
        DateTimeOffset now
    ) =>
        // The theme is a TV's; the app draws its board in the person's own light or dark.
        Draw(tenant, storeName: null, PriceScreenTheme.Dark, announcement: null, Pick(quotes, lines), logoUrl, now);

    /// <summary>The quotes of the chosen lines, in the order they came.</summary>
    private static ScreenQuotes Pick(ScreenQuotes quotes, IReadOnlyCollection<string> lines)
    {
        var visible = lines.ToHashSet(StringComparer.Ordinal);

        return quotes with
        {
            Rows = [.. quotes.Rows.Where(row => visible.Contains(row.AssetKey))],
        };
    }

    /// <summary>The lines the tenant's boards draw (<see cref="TenantBoardSettings.Draws"/>), with the board around them.</summary>
    private static PriceScreenDto Draw(
        TenantBoardSettings tenant,
        string? storeName,
        PriceScreenTheme theme,
        string? announcement,
        ScreenQuotes quotes,
        string? logoUrl,
        DateTimeOffset now
    )
    {
        var rows = quotes.Rows.Where(tenant.Draws).ToList();

        return new PriceScreenDto(
            tenant.TenantName,
            storeName,
            logoUrl,
            theme,
            announcement,
            tenant.QuoteCurrency,
            rows,
            quotes.AsOf,
            now
        );
    }
}
