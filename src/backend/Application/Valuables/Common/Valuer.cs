using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>
/// Builds the <see cref="ValuationBoard"/> one request's worth of has arithmetic is measured against,
/// and does nothing else.
/// </summary>
/// <remarks>
/// <para><b>Read once, answered from many times.</b> A fiş values every line, every tender and its
/// residual; the Kasa screen values every holding in every drawer. Each of those asked for itself
/// would be a query per line and, worse, a rate per line: two legs of one document priced off two
/// readings report a profit the counter never made. So the shop's multipliers and the day's rates are
/// loaded once, frozen into a board, and handed to <see cref="FineValuation"/>, which is pure.</para>
///
/// <para><b>All three currencies, not just the document's.</b> A dollar tender inside a lira fiş is
/// converted at the dollar's own has rate, and a drawer holds notes in whatever it was handed. The
/// board has to be able to answer for any of them, and asking per currency on demand would mean the
/// board was not a snapshot after all.</para>
///
/// <para><b>Gold comes through <see cref="PureGoldRates"/> and silver does not, and that asymmetry is
/// deliberate.</b> The counter may type a has altın rate while the feed is silent, so the gold side
/// has to go through the one owner of that decision — the same instance the drawer's writer reads, or
/// the fiş and the movements it produces would be sealed at two different figures. There is no way to
/// type a silver rate (see spec §2.8), so a silver fiş completed during an outage reports no profit
/// rather than one somebody guessed.</para>
///
/// <para><b>Building the board resolves every currency's gold rate</b>, which closes
/// <see cref="PureGoldRates.Declare"/> for all of them. Handlers therefore declare what the counter
/// typed before they ask for a board — and the guard is what says so out loud rather than letting a
/// late declaration go nowhere.</para>
///
/// <para>Scoped, alongside the <see cref="TenantRateSheet"/> and <see cref="PureGoldRates"/> it reads
/// through.</para>
/// </remarks>
internal sealed class Valuer(
    TenantRateSheet rateSheet,
    IGoldCoinCatalog coinCatalog,
    IExchangeRateService exchangeRates,
    PureGoldRates pureGoldRates
)
{
    private ValuationBoard? _board;

    /// <summary>The board for this request, loaded on first use and then reused.</summary>
    /// <remarks>
    /// <b>Loading it resolves the has altın rate for every currency, which closes
    /// <see cref="PureGoldRates.Declare"/> for all of them.</b> A handler that lets the counter type a
    /// rate while the feed is silent must declare it <i>before</i> it asks for a board — declared
    /// after, the figure could not reach anything sealed with it, and <c>Declare</c> throws rather
    /// than accepting one that would go nowhere.
    /// </remarks>
    public async Task<ValuationBoard> BoardAsync(CancellationToken cancellationToken) =>
        _board ??= await LoadAsync(cancellationToken);

    /// <summary>What <paramref name="quantity"/> of <paramref name="asset"/> counts for in has.</summary>
    /// <remarks>
    /// The convenience for callers that value one thing and have no other use for a board. Anything
    /// valuing a list — a fiş, a drawer — takes the board once and walks it, rather than awaiting per
    /// line.
    /// </remarks>
    public async Task<LegValuation> ValueAsync(
        ValuableRef asset,
        decimal quantity,
        FineMetal metal,
        CancellationToken cancellationToken
    ) => FineValuation.Of(asset, quantity, metal, await BoardAsync(cancellationToken));

    private async Task<ValuationBoard> LoadAsync(CancellationToken cancellationToken)
    {
        // This tenant's rows and nobody else's — TenantRateSheet says why that needs stating.
        var scrapRates = (await rateSheet.ScrapAsync(cancellationToken)).ToDictionary(
            entry => entry.Key,
            entry => entry.Value.PureFineness
        );

        var coinRates = await rateSheet.CoinsAsync(cancellationToken);

        // Every coin the catalog carries, at the shop's has çarpanı where it set one. Folded in here
        // rather than left to the board so that "no row means the catalog figure" is stated once, in
        // ValuationRates, where the settings screen already reads it.
        var coins = await coinCatalog.AllAsync(cancellationToken);
        var coinPureGold = coins.ToDictionary(
            entry => entry.Key,
            entry => ValuationRates.CoinPureGoldGrams(entry.Value, coinRates.GetValueOrDefault(entry.Key))
        );

        var gold = new Dictionary<DisplayCurrency, FineRate>();
        var silver = new Dictionary<DisplayCurrency, FineRate>();

        foreach (var currency in Enum.GetValues<DisplayCurrency>())
        {
            if (await pureGoldRates.ForAsync(currency, cancellationToken) is { } has)
                gold[currency] = new FineRate(has.Price, has.Source, has.AsOf);

            // GUMUS_TL / XAG_USD / XAG_EUR, off the same memoised snapshot the gold side reads.
            if ((await exchangeRates.GetMetalRatesAsync(currency, cancellationToken)).Silver is { Price: > 0m } quote)
                silver[currency] = new FineRate(quote.Price, PureGoldRateSource.Feed, quote.AsOf);
        }

        return new ValuationBoard
        {
            GoldRates = gold,
            SilverRates = silver,
            ScrapPureFineness = scrapRates,
            CoinPureGold = coinPureGold,
        };
    }
}
