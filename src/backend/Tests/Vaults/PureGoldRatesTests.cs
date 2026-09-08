using KuyumSmart.Application.Common.Models;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// <b>Besleme konuşabildiği sürece tek yetkili odur.</b> İnsan rakamı yalnızca onun sessizliğinde
/// geçerlidir, ve o zaman damgalıdır.
/// </summary>
public class PureGoldRatesTests
{
    private static PureGoldRates Rates(decimal? feed) => new(new StubExchangeRateService(feed));

    [Fact]
    public async Task FeedWins_EvenWhenSomebodyTyped()
    {
        var rates = Rates(feed: 7_050m);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await rates.ForAsync(DisplayCurrency.TRY, default);

        // Canlı beslemeyi elle girilen bir sayının ezmesi, bu tasarımın kapatmayı reddettiği kapı.
        Assert.Equal(7_050m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Feed, resolved.Value.Source);
    }

    [Fact]
    public async Task InTheFeedsSilence_TheTypedFigureStands()
    {
        var rates = Rates(feed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        var resolved = await rates.ForAsync(DisplayCurrency.TRY, default);

        Assert.Equal(7_100m, resolved!.Value.Price);
        Assert.Equal(PureGoldRateSource.Entered, resolved.Value.Source);
    }

    [Fact]
    public async Task NeitherOne_IsNoAnswerAtAll()
    {
        var resolved = await Rates(feed: null).ForAsync(DisplayCurrency.TRY, default);

        Assert.Null(resolved);
    }

    /// <summary>
    /// Kur para birimine bağlı: ₺ fiş içindeki dolar tahsilatı doların has kurunu ister. Lira için
    /// yazılan rakam dolar satırını kurtarmaz.
    /// </summary>
    [Fact]
    public async Task ADeclarationBelongsToOneCurrency()
    {
        var rates = Rates(feed: null);
        rates.Declare(DisplayCurrency.TRY, 7_100m);

        Assert.Null(await rates.ForAsync(DisplayCurrency.USD, default));
    }

    [Fact]
    public async Task TheFeedIsAskedOncePerCurrency()
    {
        var stub = new CountingExchangeRateService(7_000m);
        var rates = new PureGoldRates(stub);

        await rates.ForAsync(DisplayCurrency.TRY, default);
        await rates.ForAsync(DisplayCurrency.TRY, default);

        // Bir fiş aynı para biriminde on satır taşır; on tur atmasın.
        Assert.Equal(1, stub.Calls);
    }

    private sealed class CountingExchangeRateService(decimal? gramRate) : StubExchangeRateService(gramRate)
    {
        public int Calls { get; private set; }

        public override Task<MetalRate?> GetMetalGramRateAsync(
            SettlementUnit metalUnit,
            DisplayCurrency currency,
            CancellationToken cancellationToken = default
        )
        {
            Calls++;
            return base.GetMetalGramRateAsync(metalUnit, currency, cancellationToken);
        }
    }
}
