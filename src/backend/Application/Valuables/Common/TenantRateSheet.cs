using System.ComponentModel;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Valuables.Common;

/// <summary>
/// The tenant's own milyem and çarpan rows — <b>this</b> tenant's — read once per save.
/// </summary>
/// <remarks>
/// <para><b>The data scope's tenant, or none.</b> The tenant filter reads the scope's tenant alone, and the
/// cached copy is keyed by the same tenant. A unit of work with no tenant — the platform, or no one — gets
/// <b>no rows at all</b>: the board then falls back to the hallmark and to the catalog, which is what an
/// unconfigured tenant gets and the only honest answer when there is no tenant to ask.</para>
///
/// <para><b>One reader for both consumers.</b> <see cref="Valuer"/> builds a whole board out of these
/// and <c>ValuationService</c> asks per line; each used to read the two tables for itself, which was
/// two copies of the scoping rule — and the copy is how the rule came to be wrong in both. Scoped, so
/// a fiş that quotes a line and then values the document reads each table once.</para>
///
/// <para><b>Cached per tenant until the tenant saves</b> (<see cref="TenantRatesVersion"/>); the counter,
/// the settings page and the price screens read one copy.</para>
/// </remarks>
internal sealed class TenantRateSheet(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    ICacheService cache,
    TenantRatesVersion versions
)
{
    /// <summary>
    /// How long a tenant's margins stay cached with nothing saved — a backstop, not the rule.
    /// <c>HybridCacheService</c> caps the in-process (L1) copy at 10 minutes regardless of what is asked
    /// for here, so with only L1 registered — today's deployment — 10 minutes is the TTL that actually
    /// governs; the full hour takes effect once an L2 exists.
    /// </summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    private TenantRateRows? _rows;
    private Dictionary<Karat, TenantGoldRate>? _gold;
    private Dictionary<Karat, TenantSilverBarRate>? _silverBars;
    private Dictionary<int, TenantCoinRate>? _coins;
    private Dictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>? _fine;
    private Dictionary<SettlementUnit, TenantCurrencyRate>? _currencies;

    /// <summary>
    /// The tenant's gold rows by karat. A karat with no row is simply absent — callers fall back through
    /// <see cref="ValuationRates"/> to the hallmark itself, never to zero.
    /// </summary>
    public async Task<IReadOnlyDictionary<Karat, TenantGoldRate>> GoldAsync(CancellationToken cancellationToken) =>
        _gold ??= (await RowsAsync(cancellationToken)).Gold.ToDictionary(rate => rate.Purity);

    /// <summary>
    /// The tenant's silver bar rows by hallmark. A hallmark with no row is simply absent — callers fall
    /// back through <see cref="ValuationRates.CountedFineness"/> to the hallmark itself.
    /// </summary>
    public async Task<IReadOnlyDictionary<Karat, TenantSilverBarRate>> SilverBarsAsync(
        CancellationToken cancellationToken
    ) => _silverBars ??= (await RowsAsync(cancellationToken)).SilverBars.ToDictionary(rate => rate.Purity);

    /// <summary>The tenant's coin rows by coin id. A coin with no row is simply absent.</summary>
    public async Task<IReadOnlyDictionary<int, TenantCoinRate>> CoinsAsync(CancellationToken cancellationToken) =>
        _coins ??= (await RowsAsync(cancellationToken)).Coins.ToDictionary(rate => rate.GoldCoinId);

    /// <summary>The tenant's spread on each foreign note it trades against lira.</summary>
    public async Task<IReadOnlyDictionary<SettlementUnit, TenantCurrencyRate>> CurrenciesAsync(
        CancellationToken cancellationToken
    ) => _currencies ??= (await RowsAsync(cancellationToken)).Currencies.ToDictionary(rate => rate.Currency);

    /// <summary>
    /// The tenant's has milyem — its spread on the has line of its boards — or <c>null</c> when it has set
    /// none and has is quoted at itself (<see cref="ValuationRates.PureGoldPayableFineness"/>).
    /// </summary>
    public async Task<TenantPureGoldRate?> PureGoldAsync(CancellationToken cancellationToken) =>
        (await RowsAsync(cancellationToken)).PureGold.SingleOrDefault();

    /// <summary>
    /// The tenant's own has fiyatları for today, by metal and currency. A pair with no figure for today
    /// is simply absent, and that pair then reads the feed.
    /// </summary>
    /// <remarks>
    /// <b>Read here rather than beside the feed</b> because the question is the same one every other
    /// method on this class answers — whose figures is this document measured by. A unit of work with no
    /// tenant gets no rows and therefore the feed, which is the only honest default when there is no tenant to
    /// ask.
    /// </remarks>
    public async Task<IReadOnlyDictionary<(FineMetal Metal, DisplayCurrency Currency), TenantFineRate>> FineRatesAsync(
        CancellationToken cancellationToken
    ) => _fine ??= (await RowsAsync(cancellationToken)).Fine.ToDictionary(rate => (rate.Metal, rate.Currency));

    /// <summary>
    /// The tenant's six tables, from the cache — keyed on the tenant, the tenant's day and its margin version.
    /// </summary>
    /// <remarks>
    /// The day is in the key because today's has fiyatı is today's only: past the tenant's midnight the key
    /// is new and yesterday's row is not read. Rows travel as lists — a tuple cannot be a JSON key — and each
    /// public method above builds and memoizes its own dictionary from them, once per request.
    /// </remarks>
    private async Task<TenantRateRows> RowsAsync(CancellationToken cancellationToken)
    {
        if (_rows is not null)
            return _rows;

        if (context.DataScope.TenantId is not { } tenantId)
            return _rows = TenantRateRows.Empty;

        var today = timeProvider.GetTenantToday();
        var key = CacheTags.ForTenant(tenantId, $"tenant-rates:{today:yyyy-MM-dd}:{versions.For(tenantId)}");

        return _rows = await cache.GetOrCreateAsync(
            key,
            token => new ValueTask<TenantRateRows>(LoadAsync(today, token)),
            [CacheTags.All],
            Lifetime,
            cancellationToken
        );
    }

    private async Task<TenantRateRows> LoadAsync(DateOnly today, CancellationToken cancellationToken) =>
        new(
            await context.TenantGoldRates.AsNoTracking().ToListAsync(cancellationToken),
            await context.TenantSilverBarRates.AsNoTracking().ToListAsync(cancellationToken),
            await context.TenantCoinRates.AsNoTracking().ToListAsync(cancellationToken),
            // Today's figure only: yesterday's row is read as no row — see TenantFineRate.Day.
            await context
                .TenantFineRates.AsNoTracking()
                .Where(rate => rate.Day == today)
                .ToListAsync(cancellationToken),
            await context.TenantCurrencyRates.AsNoTracking().ToListAsync(cancellationToken),
            await context.TenantPureGoldRates.AsNoTracking().ToListAsync(cancellationToken)
        );
}

/// <summary>A tenant's six margin tables as the cache holds them.</summary>
/// <param name="PureGold">The has line's row — none, or the one a tenant may have.</param>
/// <remarks>
/// Immutable by contract, so the cache hands every quote, board and settings read the one copy instead of
/// deserializing six lists per read. The rows are entities with setters, and nothing may use them: every
/// reader reaches them through <see cref="TenantRateSheet"/>'s read-only dictionaries, loaded untracked, and
/// a save writes rows of its own off the context — never these.
/// </remarks>
[ImmutableObject(true)]
internal sealed record TenantRateRows(
    IReadOnlyList<TenantGoldRate> Gold,
    IReadOnlyList<TenantSilverBarRate> SilverBars,
    IReadOnlyList<TenantCoinRate> Coins,
    IReadOnlyList<TenantFineRate> Fine,
    IReadOnlyList<TenantCurrencyRate> Currencies,
    IReadOnlyList<TenantPureGoldRate> PureGold
)
{
    public static readonly TenantRateRows Empty = new([], [], [], [], [], []);
}
