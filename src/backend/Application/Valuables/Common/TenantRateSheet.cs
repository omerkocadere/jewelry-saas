using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>
/// The shop's own milyem and çarpan rows — <b>this</b> shop's — read once per request.
/// </summary>
/// <remarks>
/// <para><b>Explicitly scoped to the tenant, which the global query filter does not do here.</b> That
/// filter reads <c>CurrentTenantId == null || e.TenantId == CurrentTenantId</c>: a null tenant is a
/// SuperAdmin bypass and returns <i>every</i> tenant's rows. For a list that is right — a platform
/// screen showing all shops — and for a lookup keyed by hallmark or by coin it is a defect twice over.
/// Two shops with a 22K row make <c>ToDictionaryAsync</c> throw on the duplicate key, and one other
/// shop configured makes a document quietly measure its metal against a stranger's milyem. So the
/// predicate is written out, and a request with no tenant of its own gets <b>no rows at all</b> — the
/// board then falls back to the hallmark and to the catalog, which is what an unconfigured shop gets
/// and the only honest answer when there is no shop to ask.</para>
///
/// <para>This is the documented exception to "never hand-write <c>WHERE TenantId = X</c>". That rule
/// exists to stop a second, weaker copy of the isolation filter; the predicate here is <i>narrower</i>
/// than the global one and composes with it harmlessly. The question is not "may this request see the
/// row" but "whose figures is this document measured by", and the SuperAdmin bypass has no answer to
/// that.</para>
///
/// <para><b>One reader for both consumers.</b> <see cref="Valuer"/> builds a whole board out of these
/// and <c>ValuationService</c> asks per line; each used to read the two tables for itself, which was
/// two copies of the scoping rule — and the copy is how the rule came to be wrong in both. Scoped, so
/// a fiş that quotes a line and then values the document reads each table once.</para>
/// </remarks>
internal sealed class TenantRateSheet(IApplicationDbContext context, ICurrentUser currentUser, TimeProvider timeProvider)
{
    private Dictionary<Karat, TenantScrapRate>? _scrap;
    private Dictionary<Karat, TenantBarRate>? _bars;
    private Dictionary<int, TenantCoinRate>? _coins;
    private Dictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>? _fine;
    private Dictionary<SettlementUnit, TenantCurrencyRate>? _currencies;

    /// <summary>
    /// The tenant's scrap rows by hallmark. A hallmark with no row is simply absent — callers fall
    /// back through <see cref="ValuationRates"/> to the hallmark itself, never to zero.
    /// </summary>
    public async Task<IReadOnlyDictionary<Karat, TenantScrapRate>> ScrapAsync(CancellationToken cancellationToken) =>
        _scrap ??= await LoadAsync(context.TenantScrapRates, rate => rate.Purity, cancellationToken);

    /// <summary>
    /// The tenant's bullion rows by hallmark. A hallmark with no row is simply absent — callers fall
    /// back through <see cref="ValuationRates.BarPureFineness"/> to the hallmark itself.
    /// </summary>
    public async Task<IReadOnlyDictionary<Karat, TenantBarRate>> BarsAsync(CancellationToken cancellationToken) =>
        _bars ??= await LoadAsync(context.TenantBarRates, rate => rate.Purity, cancellationToken);

    /// <summary>The tenant's coin rows by coin id. A coin with no row is simply absent.</summary>
    public async Task<IReadOnlyDictionary<int, TenantCoinRate>> CoinsAsync(CancellationToken cancellationToken) =>
        _coins ??= await LoadAsync(context.TenantCoinRates, rate => rate.GoldCoinId, cancellationToken);

    /// <summary>The shop's spread on each foreign note it trades against lira.</summary>
    public async Task<IReadOnlyDictionary<SettlementUnit, TenantCurrencyRate>> CurrenciesAsync(
        CancellationToken cancellationToken
    ) => _currencies ??= await LoadAsync(context.TenantCurrencyRates, rate => rate.Currency, cancellationToken);

    /// <summary>
    /// The tenant's own has fiyatları for today, by metal and currency. A pair with no figure for today
    /// is simply absent, and that pair then reads the feed.
    /// </summary>
    /// <remarks>
    /// <b>Read here rather than beside the feed</b> because the question is the same one every other
    /// method on this class answers — whose figures is this document measured by — and the SuperAdmin
    /// bypass has no answer to it. A request with no tenant of its own gets no rows and therefore the
    /// feed, which is the only honest default when there is no shop to ask.
    /// </remarks>
    public async Task<
        IReadOnlyDictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>
    > FineRatesAsync(CancellationToken cancellationToken) =>
        _fine ??= await LoadAsync(
            // Today's figure only: yesterday's row is read as no row — see TenantFineRate.Day.
            context.TenantFineRates.Where(rate => rate.Day == timeProvider.GetShopToday()),
            rate => (rate.Metal, rate.Currency),
            cancellationToken
        );

    /// <summary>
    /// This tenant's rows of <paramref name="rows"/>, keyed — or none at all for a request with no tenant
    /// of its own. The class remarks say why the predicate is written out; this is the one place it is.
    /// </summary>
    private async Task<Dictionary<TKey, TRate>> LoadAsync<TRate, TKey>(
        IQueryable<TRate> rows,
        Func<TRate, TKey> keyOf,
        CancellationToken cancellationToken
    )
        where TRate : class, ITenantEntity
        where TKey : notnull =>
        currentUser.TenantId is { } tenantId
            ? await rows.AsNoTracking().Where(rate => rate.TenantId == tenantId).ToDictionaryAsync(keyOf, cancellationToken)
            : [];
}
