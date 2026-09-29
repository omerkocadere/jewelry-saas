using System.Text.RegularExpressions;
using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>
/// What a board shows, given the shop's prices — a TV by its own settings (<see cref="PriceScreenBoard.Compose"/>),
/// the app by the shop's (<see cref="PriceScreenBoard.ComposeShop"/>).
/// </summary>
public class PriceScreenBoardTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 28, 11, 32, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset FeedReadAt = Now.AddSeconds(-3);

    private static readonly QuotedValuable Lira = Cash(SettlementUnit.TRY, 1m, 1m);
    private static readonly QuotedValuable Dollar = Cash(SettlementUnit.USD, 40.90m, 41.45m);
    private static readonly QuotedValuable Ceyrek = new("COIN:3", ValuableKind.GoldCoin, null, null, 3, "CEYREK_YENI", 11_100m, 11_450m);
    private static readonly QuotedValuable Gram = new("BAR:24", ValuableKind.GoldBar, Karat.Karat24, null, null, null, 6_950m, 7_050m);
    private static readonly QuotedValuable Scrap22 = new("SCRAP:22", ValuableKind.ScrapGold, Karat.Karat22, null, null, null, 6_230m, null);

    private static readonly ScreenQuotes Quotes = new([Lira, Dollar, Ceyrek, Gram, Scrap22], FeedReadAt);

    [Fact]
    public void Compose_ShowsOnlyTheScreensChosenAssets_InCatalogOrder()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["SCRAP:22", "BAR:24", "COIN:3"]), Quotes, logoUrl: null, Now);

        Assert.Equal(["COIN:3", "BAR:24", "SCRAP:22"], screen.Rows.Select(row => row.AssetKey));
    }

    /// <summary>A board quoting dollars without the shop's accepted notice is evidence against it.</summary>
    [Fact]
    public void Compose_HidesCurrencies_WithoutConsent()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["CASH:USD", "BAR:24"], currencies: false), Quotes, null, Now);

        Assert.DoesNotContain(screen.Rows, row => row.Kind == ValuableKind.Cash);
    }

    [Fact]
    public void Compose_ShowsCurrencies_OnceConsented()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["CASH:USD"], currencies: true), Quotes, null, Now);

        var dollar = Assert.Single(screen.Rows);
        Assert.Equal((40.90m, 41.45m), (dollar.Buy, dollar.Sell));
    }

    [Fact]
    public void Compose_NeverListsTheQuoteCurrencyAgainstItself()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["CASH:TRY", "CASH:USD"], currencies: true), Quotes, null, Now);

        Assert.DoesNotContain(screen.Rows, row => row.AssetKey == "CASH:TRY");
    }

    /// <summary>An unquoted side stays on the screen as a gap — the TV says "ask for a price", never 0.</summary>
    [Fact]
    public void Compose_KeepsAnUnquotedRow_Empty()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["SCRAP:22"]), Quotes, null, Now);

        var row = Assert.Single(screen.Rows);
        Assert.Equal(6_230m, row.Buy);
        Assert.Null(row.Sell);
    }

    /// <summary>The shop's spread on a note is against lira; a board in dollars has no honest kur for a note.</summary>
    [Fact]
    public void ABoardNotInLira_ShowsNoNotes_EvenWithCurrenciesOn()
    {
        var screen = PriceScreenBoard.Compose(
            Config(visible: ["CASH:TRY", "CASH:USD", "BAR:24"], currencies: true, DisplayCurrency.USD),
            Quotes,
            null,
            Now
        );

        Assert.DoesNotContain(screen.Rows, row => row.Kind == ValuableKind.Cash);
        Assert.Contains(screen.Rows, row => row.AssetKey == "BAR:24");
    }

    [Fact]
    public void Compose_CarriesTheShop_TheFeedsTime_AndTheServersClock()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["BAR:24"]), Quotes, "https://cdn/logo.webp", Now);

        Assert.Equal(("Goldman", "Avcılar", "https://cdn/logo.webp"), (screen.TenantName, screen.StoreName, screen.LogoUrl));
        Assert.Equal((PriceScreenTheme.Light, "Açığız"), (screen.Theme, screen.Announcement));
        Assert.Equal((FeedReadAt, Now), (screen.PricesAsOf, screen.ServerTime));
        Assert.Equal("CEYREK_YENI", PriceScreenBoard.Compose(Config(visible: ["COIN:3"]), Quotes, null, Now).Rows[0].CoinCode);
    }

    /// <summary>
    /// A TV's browser is public. Nothing on the wire may say how a price was made — a margin and a
    /// purity together are the shop's cost.
    /// </summary>
    [Fact]
    public void TheScreenCarriesPricesNotTheirMaking()
    {
        var making = new Regex("Fineness|Margin|Spread|PureGold|Cost|Milyem|Rate", RegexOptions.IgnoreCase);

        var fields = typeof(PriceScreenDto).GetProperties().Concat(typeof(PriceScreenRowDto).GetProperties()).Select(p => p.Name);

        Assert.DoesNotContain(fields, making.IsMatch);
    }

    /// <summary>The app's own board has no screen to choose for it: everything the counter prices.</summary>
    [Fact]
    public void TheShopsOwnBoard_ListsEveryPricedLine_InCatalogOrder()
    {
        var board = PriceScreenBoard.ComposeShop(Shop(currencies: true), Quotes, null, Now);

        Assert.Equal(["CASH:USD", "COIN:3", "BAR:24", "SCRAP:22"], board.Rows.Select(row => row.AssetKey));
    }

    /// <summary>
    /// A shop's own computer can face its window as well as any TV, so the notes wait for the same
    /// accepted notice there too.
    /// </summary>
    [Fact]
    public void TheShopsOwnBoard_HidesCurrencies_WithoutConsent()
    {
        var board = PriceScreenBoard.ComposeShop(Shop(currencies: false), Quotes, null, Now);

        Assert.DoesNotContain(board.Rows, row => row.Kind == ValuableKind.Cash);
        Assert.Equal(3, board.Rows.Count);
    }

    [Fact]
    public void TheShopsOwnBoard_NotInLira_ShowsNoNotes()
    {
        var board = PriceScreenBoard.ComposeShop(Shop(currencies: true, DisplayCurrency.USD), Quotes, null, Now);

        Assert.DoesNotContain(board.Rows, row => row.Kind == ValuableKind.Cash);
    }

    /// <summary>The whole shop's board stands in no one branch, and carries no screen's running line.</summary>
    [Fact]
    public void TheShopsOwnBoard_CarriesTheShop_ButNoStoreAndNoAnnouncement()
    {
        var board = PriceScreenBoard.ComposeShop(Shop(), Quotes, "https://cdn/logo.webp", Now);

        Assert.Equal(("Goldman", null, "https://cdn/logo.webp"), (board.TenantName, board.StoreName, board.LogoUrl));
        Assert.Null(board.Announcement);
        Assert.Equal((FeedReadAt, Now), (board.PricesAsOf, board.ServerTime));
    }

    private static QuotedValuable Cash(SettlementUnit currency, decimal buy, decimal sell) =>
        new($"CASH:{currency}", ValuableKind.Cash, null, currency, null, null, buy, sell);

    private static ShopBoardSettings Shop(bool currencies = false, DisplayCurrency currency = DisplayCurrency.TRY) =>
        new(TenantName: "Goldman", LogoKey: null, ShowCurrencies: currencies, QuoteCurrency: currency);

    private static PriceScreenConfig Config(
        IReadOnlyList<string> visible,
        bool currencies = false,
        DisplayCurrency currency = DisplayCurrency.TRY
    ) =>
        new(
            ScreenId: 1,
            StoreName: "Avcılar",
            Theme: PriceScreenTheme.Light,
            Announcement: "Açığız",
            VisibleAssets: visible,
            Shop: Shop(currencies, currency)
        );
}
