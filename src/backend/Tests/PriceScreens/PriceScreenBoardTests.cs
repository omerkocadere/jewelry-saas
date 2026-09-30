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

    private static readonly PriceScreenRowDto Lira = Cash(SettlementUnit.TRY, 1m, 1m);
    private static readonly PriceScreenRowDto Dollar = Cash(SettlementUnit.USD, 40.90m, 41.45m);
    private static readonly PriceScreenRowDto Ceyrek = new("COIN:3", PriceScreenLineKind.GoldCoin, null, null, "CEYREK_YENI", 11_100m, 11_450m);
    private static readonly PriceScreenRowDto Gram = new("BAR:24", PriceScreenLineKind.GoldBar, Karat.Karat24, null, null, 6_950m, 7_050m);
    private static readonly PriceScreenRowDto Scrap22 = new("SCRAP:22", PriceScreenLineKind.ScrapGold, Karat.Karat22, null, null, 6_230m, null);

    private static readonly PriceScreenRowDto Has = new(PriceScreenLines.PureGoldKey, PriceScreenLineKind.PureGold, null, null, null, 6_560m, 6_625m);

    private static readonly ScreenQuotes Quotes = new([Has, Lira, Dollar, Ceyrek, Gram, Scrap22], FeedReadAt);

    [Fact]
    public void Compose_ShowsOnlyTheScreensChosenAssets_InCatalogOrder()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["SCRAP:22", "BAR:24", "COIN:3"]), Quotes, logoUrl: null, Now);

        Assert.Equal(["COIN:3", "BAR:24", "SCRAP:22"], screen.Rows.Select(row => row.AssetKey));
    }

    /// <summary>The has line is a line like any other on a TV: shown when the screen has it ticked, first.</summary>
    [Fact]
    public void Compose_ShowsTheHasLine_WhenTheScreenHasIt()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["BAR:24", PriceScreenLines.PureGoldKey]), Quotes, null, Now);

        Assert.Equal([PriceScreenLines.PureGoldKey, "BAR:24"], screen.Rows.Select(row => row.AssetKey));
        Assert.Equal((6_560m, 6_625m), (screen.Rows[0].Buy, screen.Rows[0].Sell));
    }

    /// <summary>The app's own board carries every line the shop prices, has first.</summary>
    [Fact]
    public void ComposeShop_HeadsWithTheHasLine()
    {
        var board = PriceScreenBoard.ComposeShop(Shop(currencies: false), Quotes, null, Now);

        Assert.Equal(PriceScreenLineKind.PureGold, board.Rows[0].Kind);
    }

    /// <summary>A board quoting dollars without the shop's accepted notice is evidence against it.</summary>
    [Fact]
    public void Compose_HidesCurrencies_WithoutConsent()
    {
        var screen = PriceScreenBoard.Compose(Config(visible: ["CASH:USD", "BAR:24"], currencies: false), Quotes, null, Now);

        Assert.DoesNotContain(screen.Rows, row => row.Kind == PriceScreenLineKind.Cash);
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

        Assert.DoesNotContain(screen.Rows, row => row.Kind == PriceScreenLineKind.Cash);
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

        Assert.Equal([PriceScreenLines.PureGoldKey, "CASH:USD", "COIN:3", "BAR:24", "SCRAP:22"], board.Rows.Select(row => row.AssetKey));
    }

    /// <summary>
    /// A shop's own computer can face its window as well as any TV, so the notes wait for the same
    /// accepted notice there too.
    /// </summary>
    [Fact]
    public void TheShopsOwnBoard_HidesCurrencies_WithoutConsent()
    {
        var board = PriceScreenBoard.ComposeShop(Shop(currencies: false), Quotes, null, Now);

        Assert.DoesNotContain(board.Rows, row => row.Kind == PriceScreenLineKind.Cash);
        Assert.Equal(4, board.Rows.Count);
    }

    [Fact]
    public void TheShopsOwnBoard_NotInLira_ShowsNoNotes()
    {
        var board = PriceScreenBoard.ComposeShop(Shop(currencies: true, DisplayCurrency.USD), Quotes, null, Now);

        Assert.DoesNotContain(board.Rows, row => row.Kind == PriceScreenLineKind.Cash);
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

    private static PriceScreenRowDto Cash(SettlementUnit currency, decimal buy, decimal sell) =>
        new($"CASH:{currency}", PriceScreenLineKind.Cash, null, currency, null, buy, sell);

    private static ShopBoardSettings Shop(bool currencies = false, DisplayCurrency currency = DisplayCurrency.TRY) =>
        new(TenantName: "Goldman", LogoKey: null, ShowCurrencies: currencies, QuoteCurrency: currency);

    private static PriceScreenConfig Config(
        IReadOnlyList<string> visible,
        bool currencies = false,
        DisplayCurrency currency = DisplayCurrency.TRY
    ) =>
        new(
            StoreName: "Avcılar",
            Theme: PriceScreenTheme.Light,
            Announcement: "Açığız",
            VisibleAssets: visible,
            Shop: Shop(currencies, currency)
        );
}
