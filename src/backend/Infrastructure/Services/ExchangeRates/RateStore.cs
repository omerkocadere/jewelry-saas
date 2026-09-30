using System.Collections.Frozen;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using KuyumSmart.Domain.ExchangeRates;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Infrastructure.Services.ExchangeRates;

/// <summary>What the store found for one provider on one instrument.</summary>
/// <param name="Latest">The newest reading inside the freshness window.</param>
/// <param name="Baseline">
/// What the same provider was quoting just before it, or <see langword="null"/> when there was only
/// the one row. Kept here rather than judged here so a change to the deviation threshold takes effect
/// on the next request instead of waiting for the cache to turn over.
/// </param>
public sealed record StoredRate(ExchangeRate Latest, decimal? Baseline);

/// <summary>One load of the rate table, and the stamp that tells it from every other load.</summary>
/// <param name="Stamp">Rises with every load in this process — what a price board keys itself on.</param>
/// <remarks>
/// Immutable — nothing touches a row once <see cref="RateStore.LoadAsync"/> has rescaled it — so the cache
/// hands every request the one copy rather than deserializing a fresh one per read: every price, every
/// product list and every tick of every open board reads this.
/// </remarks>
[ImmutableObject(true)]
public sealed record RateSnapshot(long Stamp, Dictionary<string, StoredRate> Rates)
{
    /// <summary>
    /// The rates frozen for the many lookups that follow, once per load rather than once per request. A
    /// <see cref="FrozenDictionary{TKey, TValue}"/> cannot come back out of System.Text.Json — it has no
    /// public add — so the cache holds the <see cref="Dictionary{TKey, TValue}"/> and this is built on
    /// first use. Two requests racing here only build equal copies.
    /// </summary>
    [JsonIgnore]
    public FrozenDictionary<string, StoredRate> Frozen => field ??= Rates.ToFrozenDictionary();
}

/// <summary>
/// The only code that reads the <c>ExchangeRates</c> table.
/// </summary>
/// <remarks>
/// <para><b>One seek per instrument, not one scan per window.</b> The rows are written by a job
/// outside this codebase roughly every 4 s on weekdays, so the table gains tens of
/// thousands of rows a day and never shrinks. Ranking the whole freshness window and then discarding
/// all but the newest few read about thirty rows for every one it kept, and — worse — tied the cost of
/// the read to <see cref="ExchangeRateOptions.MaxRateAgeMinutes"/>, so widening the window to let a
/// seeded row survive in Development quietly made the query enormous. <c>CROSS APPLY … TOP (n)</c>
/// asks for exactly the rows it uses, and its cost no longer depends on how far back the window
/// reaches.
/// </para>
/// <para><b>Unknown symbols cannot take the feed down.</b> The join is driven from our own enums
/// outwards, so a symbol the writer invented — or one this enum has since dropped, like the coin
/// quotes the writer may still send — is never selected. Reading one would throw while materialising
/// the shared snapshot and fail <i>every</i> instrument at once — gold, silver, dollars — not merely the
/// unknown row.</para>
/// </remarks>
public sealed class RateStore(IApplicationDbContext dbContext, TimeProvider timeProvider)
{
    /// <summary>
    /// Loads the newest <paramref name="rowsPerPair"/> readings for every (provider, instrument) pair
    /// written within <paramref name="maxAgeMinutes"/>, keyed by <see cref="KeyFor"/>.
    /// </summary>
    public async Task<Dictionary<string, StoredRate>> LoadAsync(
        int maxAgeMinutes,
        int rowsPerPair,
        CancellationToken cancellationToken
    )
    {
        var cutoff = timeProvider.GetUtcNow().AddMinutes(-maxAgeMinutes);

        var rows = await dbContext
            .ExchangeRates.FromSqlRaw(
                Sql,
                new SqlParameter("@codes", string.Join(',', Enum.GetNames<CurrencyCode>())),
                new SqlParameter("@rows", rowsPerPair),
                new SqlParameter("@cutoff", cutoff)
            )
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        // Per gram before anything reads them — the baseline below included, or a kilo-quoted pair would
        // judge its own newest reading against a history a thousand times larger. Untracked rows fresh
        // off this query, rescaled exactly once, here; see FeedUnits for why the table holds kilos.
        foreach (var row in rows)
        {
            row.BuyingPrice = FeedUnits.PerGram(row.SourceSymbol, row.BuyingPrice);
            row.SellingPrice = FeedUnits.PerGram(row.SourceSymbol, row.SellingPrice);
        }

        return rows.GroupBy(r => (r.Provider, r.CurrencyCode))
            .ToDictionary(
                g => KeyFor(g.Key.Provider, g.Key.CurrencyCode),
                g =>
                {
                    // (QueryDate, Id) rather than QueryDate alone: a batch written in one transaction
                    // shares a timestamp, and Id is unique, so this picks the same row every time.
                    var latest = g.MaxBy(r => (r.QueryDate, r.Id))!;
                    var baseline = RateBaseline.From(g.Where(r => r.Id != latest.Id).Select(r => r.BuyingPrice));
                    return new StoredRate(latest, baseline);
                }
            );
    }

    /// <summary>
    /// The snapshot key for a pair.
    /// </summary>
    /// <remarks>
    /// A string, not the <c>(Provider, CurrencyCode)</c> tuple it stands for: the snapshot is handed to
    /// <c>HybridCache</c>, which serialises through System.Text.Json, and a tuple cannot be a JSON
    /// property name.
    /// </remarks>
    public static string KeyFor(Provider provider, CurrencyCode code) => $"{(int)provider}_{(int)code}";

    // Driven from our own enums outwards: every provider crossed with every instrument we know, and
    // for each of those a seek for its newest few rows. IX_ExchangeRates_Provider_CurrencyCode_QueryDate
    // covers the predicate and the ordering, so each apply is a range seek that stops after TOP (n).
    //
    // The provider list is the only text built rather than parameterised, and it is built by casting
    // an enum to int — there is no string from outside this assembly anywhere in it. Everything a
    // caller supplies (@codes, @rows, @cutoff) is a real parameter.
    //
    // EVERY mapped property of ExchangeRate must appear in both SELECT lists. FromSqlRaw materialises
    // the entity, so a column missing here throws "The required column 'X' was not present" — which
    // surfaces as every pair reading Unavailable, indistinguishable from a dead feed. Adding a column
    // to the entity means adding it here too.
    //
    // And to IX_ExchangeRates_Provider_CurrencyCode_QueryDate's INCLUDE (ExchangeRateConfiguration).
    // That index must cover this query: one column short and every row costs a key lookup, which is
    // how this read once cost ~750 ms instead of ~20 ms.
    private static readonly string Sql = $"""
        SELECT r.[Id], r.[Provider], r.[CurrencyCode], r.[BuyingPrice], r.[SellingPrice], r.[RateDate], r.[QueryDate], r.[SourceSymbol]
        FROM (VALUES {ProviderValues}) AS p([Provider])
        CROSS JOIN STRING_SPLIT(@codes, ',') AS c
        CROSS APPLY (
            SELECT TOP (@rows)
                e.[Id], e.[Provider], e.[CurrencyCode], e.[BuyingPrice], e.[SellingPrice], e.[RateDate], e.[QueryDate], e.[SourceSymbol]
            FROM [ExchangeRates] AS e
            WHERE e.[Provider] = p.[Provider]
              AND e.[CurrencyCode] = c.[value]
              AND e.[QueryDate] >= @cutoff
            ORDER BY e.[QueryDate] DESC, e.[Id] DESC
        ) AS r
        """;

    private static string ProviderValues =>
        string.Join(
            ',',
            Enum.GetValues<Provider>().Select(p => $"({((int)p).ToString(CultureInfo.InvariantCulture)})")
        );
}
