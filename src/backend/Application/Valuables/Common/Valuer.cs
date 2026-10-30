using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>
/// Builds the two <see cref="ValuationBoard"/>s one request's worth of has arithmetic is measured
/// against — the one a fiş is sealed on and the one stock is counted on — and does nothing else.
/// </summary>
/// <remarks>
/// <para><b>Read once, answered from many times.</b> A fiş values every line, every tender and its
/// residual; the Kasa screen values every holding in every drawer. Each of those asked for itself
/// would be a query per line and, worse, a rate per line: two legs of one document priced off two
/// readings report a profit the counter never made. So the tenant's çarpanları and the day's rates are
/// loaded once, frozen into a board, and handed to <see cref="FineValuation"/>, which is pure.</para>
///
/// <para><b>Two boards, and the one difference between them is whose has rate.</b> A fiş is a trade:
/// the label its price came from, the floor that price is held to, the has its money counts for, what
/// it earned and the grams a debt is carried in all have to work off one rate, and that rate is the
/// market's. So <see cref="DocumentBoardAsync"/> carries the market alone. What the tenant holds is not a
/// trade: the cash in a drawer is counted at what the owner says has is worth today — "bugün has 7.000"
/// — and stays there all day, so <see cref="HoldingsBoardAsync"/> lays today's
/// <see cref="TenantFineRate"/> over the market. That figure reaches no fiş. Sealed at it, a document's
/// profit was its margin plus the gap between two rates, and the label the counter read off the feed
/// could sit under the floor the server held it to.</para>
///
/// <para><b>The çarpanları are the same on both, and loaded once.</b> What a çeyrek or a gram of 22K
/// counts for is tenant policy that does not depend on whose rate is asked, so a request that builds
/// both boards reads the sheets and the catalog a single time and the two boards share one table.</para>
///
/// <para><b>All three currencies and both registers, not just the document's.</b> A dollar tender
/// inside a lira fiş is converted at the dollar's own has rate, and a drawer holds notes in whatever it
/// was handed. A board has to be able to answer for any of them, and asking per currency on demand
/// would mean the board was not a snapshot after all.</para>
///
/// <para><b>Every market rate comes through <see cref="FineGramRates"/>, silver included.</b> That is
/// what lets a figure the counter typed reach the legs it was typed for — the same instance the fiş
/// handler declares into.</para>
///
/// <para><b>Building either board resolves every pair's market rate</b>, which closes
/// <see cref="FineGramRates.Declare"/> for all of them. Handlers therefore declare what the counter
/// typed before they ask for a board — and the guard is what says so out loud rather than letting a
/// late declaration go nowhere.</para>
///
/// <para>Scoped, alongside the <see cref="TenantRateSheet"/> and <see cref="FineGramRates"/> it reads
/// through.</para>
/// </remarks>
internal sealed class Valuer(TenantRateSheet rateSheet, IGoldCoinCatalog coinCatalog, FineGramRates fineRates)
{
    private IReadOnlyDictionary<ValuableRef, decimal>? _conversions;
    private ValuationBoard? _document;
    private ValuationBoard? _holdings;

    /// <summary>The board a fiş is sealed on: the market's rates and the tenant's çarpanları.</summary>
    /// <remarks>
    /// <para>Loaded on first use and then reused for the request.</para>
    ///
    /// <para><b>Loading it resolves the has rate for every metal and currency, which closes
    /// <see cref="FineGramRates.Declare"/> for all of them.</b> A handler that lets the counter type a
    /// rate while the feed is silent must declare it <i>before</i> it asks for a board — declared
    /// after, the figure could not reach anything sealed with it, and <c>Declare</c> throws rather
    /// than accepting one that would go nowhere.</para>
    /// </remarks>
    public async Task<ValuationBoard> DocumentBoardAsync(CancellationToken cancellationToken) =>
        _document ??= await LoadAsync(fineRates.ForAsync, cancellationToken);

    /// <summary>
    /// The board the tenant's holdings are counted on: its own has fiyatı for today over the market's
    /// rates, and the same çarpanları.
    /// </summary>
    /// <remarks>
    /// For the Kasa card, Varlıklarım and a transfer's has — never for a fiş. Loaded on first use and
    /// then reused; it closes <see cref="FineGramRates.Declare"/> exactly as the document board does.
    /// </remarks>
    public async Task<ValuationBoard> HoldingsBoardAsync(CancellationToken cancellationToken) =>
        _holdings ??= await LoadAsync(HoldingsRateAsync, cancellationToken);

    /// <summary>
    /// The has rate one pair of the tenant's holdings is counted at: its own figure for today, else the
    /// market's.
    /// </summary>
    private async Task<FineRate?> HoldingsRateAsync(
        FineMetal metal,
        DisplayCurrency currency,
        CancellationToken cancellationToken
    )
    {
        // Asked before the tenant's row is consulted, and on purpose: resolving every pair is what closes
        // FineGramRates.Declare, the guard that catches a handler declaring a typed rate too late to
        // reach anything. Skipping the call for an overridden pair would make that guard depend on which
        // pairs a tenant happens to have configured.
        var market = await fineRates.ForAsync(metal, currency, cancellationToken);

        // Today's own has fiyatı wins outright — yesterday's never reaches here (TenantFineRate.Day). A row
        // that is zero or absent is no answer at all and leaves the pair on the market, which is how
        // clearing one, or a new day, returns the tenant to the feed. Read once per request by the sheet.
        var tenantRates = await rateSheet.FineRatesAsync(cancellationToken);

        if (tenantRates.GetValueOrDefault((metal, currency)) is { GramPrice: > 0m } tenant)
            return new FineRate(tenant.GramPrice, PureGoldRateSource.Tenant, tenant.LastModified ?? tenant.Created);

        return market;
    }

    /// <summary>
    /// One board: every pair's rate as <paramref name="rateOf"/> answers it, over the shared çarpanları.
    /// </summary>
    private async Task<ValuationBoard> LoadAsync(
        Func<FineMetal, DisplayCurrency, CancellationToken, Task<FineRate?>> rateOf,
        CancellationToken cancellationToken
    )
    {
        var conversions = await ConversionsAsync(cancellationToken);

        var gold = new Dictionary<DisplayCurrency, FineRate>();
        var silver = new Dictionary<DisplayCurrency, FineRate>();

        foreach (var currency in Enum.GetValues<DisplayCurrency>())
        {
            if (await rateOf(FineMetal.Gold, currency, cancellationToken) is { } has)
                gold[currency] = has;

            if (await rateOf(FineMetal.Silver, currency, cancellationToken) is { } gumus)
                silver[currency] = gumus;
        }

        return new ValuationBoard
        {
            GoldRates = gold,
            SilverRates = silver,
            FineConversions = conversions,
        };
    }

    /// <summary>The tenant's hasa dönüşüm çarpanları, resolved once for the request and shared by both
    /// boards.</summary>
    /// <remarks>
    /// The data scope's tenant's rows, through <see cref="TenantRateSheet"/>. Every fallback is spent inside
    /// <see cref="ValuationRates.FineConversions"/>, so a board carries the tenant's final answer per valuable and the
    /// arithmetic reading it decides nothing.
    /// </remarks>
    private async Task<IReadOnlyDictionary<ValuableRef, decimal>> ConversionsAsync(
        CancellationToken cancellationToken
    ) =>
        _conversions ??= ValuationRates.FineConversions(
            await rateSheet.GoldAsync(cancellationToken),
            await rateSheet.SilverBarsAsync(cancellationToken),
            await coinCatalog.AllAsync(cancellationToken),
            await rateSheet.CoinsAsync(cancellationToken)
        );
}
