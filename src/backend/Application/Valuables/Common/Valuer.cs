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
/// readings report a profit the counter never made. So the shop's çarpanları and the day's rates are
/// loaded once, frozen into a board, and handed to <see cref="FineValuation"/>, which is pure.</para>
///
/// <para><b>All three currencies and both registers, not just the document's.</b> A dollar tender
/// inside a lira fiş is converted at the dollar's own has rate, and a drawer holds notes in whatever it
/// was handed. The board has to be able to answer for any of them, and asking per currency on demand
/// would mean the board was not a snapshot after all.</para>
///
/// <para><b>Every market rate comes through <see cref="FineGramRates"/>, silver included.</b> That is
/// what lets a figure the counter typed reach the legs it was typed for — the same instance the fiş
/// handler declares into. Silver used to be read straight off the feed here instead, which meant a
/// typed figure could never reach a silver fiş and a silver document during an outage could never
/// report what it earned.</para>
///
/// <para><b>And the shop's own board is laid over it here.</b> A <see cref="TenantFineRate"/> wins
/// outright, for the same reason the shop's has çarpanı wins over the catalog's: both are the owner
/// saying what their shop trades at, and this is the one place that composition happens. Which is why
/// the shop's has fiyatı is read beside its çarpanları rather than inside the class that answers what
/// the feed said — see <see cref="FineGramRates"/>.</para>
///
/// <para><b>Building the board resolves every pair's rate</b>, which closes
/// <see cref="FineGramRates.Declare"/> for all of them. Handlers therefore declare what the counter
/// typed before they ask for a board — and the guard is what says so out loud rather than letting a
/// late declaration go nowhere.</para>
///
/// <para>Scoped, alongside the <see cref="TenantRateSheet"/> and <see cref="FineGramRates"/> it reads
/// through.</para>
/// </remarks>
internal sealed class Valuer(TenantRateSheet rateSheet, IGoldCoinCatalog coinCatalog, FineGramRates fineRates)
{
    private ValuationBoard? _board;

    /// <summary>The board for this request, loaded on first use and then reused.</summary>
    /// <remarks>
    /// <b>Loading it resolves the has rate for every metal and currency, which closes
    /// <see cref="FineGramRates.Declare"/> for all of them.</b> A handler that lets the counter type a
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
        // This tenant's rows and nobody else's — TenantRateSheet says why that needs stating. Every
        // fallback is spent inside FineConversions, so the board carries the shop's final answer per
        // valuable and the arithmetic reading it decides nothing.
        var conversions = ValuationRates.FineConversions(
            await rateSheet.ScrapAsync(cancellationToken),
            await rateSheet.BarsAsync(cancellationToken),
            await coinCatalog.AllAsync(cancellationToken),
            await rateSheet.CoinsAsync(cancellationToken)
        );

        var shopRates = await rateSheet.FineRatesAsync(cancellationToken);

        var gold = new Dictionary<DisplayCurrency, FineRate>();
        var silver = new Dictionary<DisplayCurrency, FineRate>();

        foreach (var currency in Enum.GetValues<DisplayCurrency>())
        {
            if (await RateAsync(FineMetal.Gold, currency) is { } has)
                gold[currency] = has;

            if (await RateAsync(FineMetal.Silver, currency) is { } gumus)
                silver[currency] = gumus;
        }

        return new ValuationBoard
        {
            GoldRates = gold,
            SilverRates = silver,
            FineConversions = conversions,
        };

        async Task<FineRate?> RateAsync(FineMetal metal, DisplayCurrency currency)
        {
            // Asked before the shop's row is consulted, and on purpose: resolving every pair is what
            // closes FineGramRates.Declare, the guard that catches a handler declaring a typed rate too
            // late to reach anything. Skipping the call for an overridden pair would make that guard
            // depend on which pairs a shop happens to have configured.
            var market = await fineRates.ForAsync(metal, currency, cancellationToken);

            // Today's own has fiyatı wins outright — yesterday's never reaches here (TenantFineRate.Day). A
            // row that is zero or absent is no answer at all and leaves the pair on the market, which is how
            // clearing one, or a new day, returns the shop to the feed.
            if (shopRates.GetValueOrDefault((metal, currency)) is { GramPrice: > 0m } shop)
                return new FineRate(shop.GramPrice, PureGoldRateSource.Shop, shop.LastModified ?? shop.Created);

            return market is { } quote ? new FineRate(quote.Price, quote.Source, quote.AsOf) : null;
        }
    }
}
