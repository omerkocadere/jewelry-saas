using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Infrastructure.Services.ExchangeRates;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.ExchangeRates;

/// <summary>
/// Runs the snapshot query against a real SQL Server.
/// </summary>
/// <remarks>
/// <para><b>Hand-written SQL that nothing else could check.</b> EF cannot express top-N-per-group, so
/// the read is <c>CROSS APPLY … TOP (n)</c> driven from our own enums through <c>STRING_SPLIT</c>. No
/// in-memory or SQLite provider executes that, and a mistake in it does not look like a bug: every
/// instrument reads as unavailable, exactly as a dead feed does.</para>
///
/// <para><b>The shape being pinned.</b> The query used to rank the whole freshness window and throw
/// away all but the newest few — roughly thirty rows read for each one kept, and a cost that grew
/// with the window, so widening it in Development quietly made the read enormous. These tests hold
/// the new shape to the same answers.</para>
/// </remarks>
[Collection(SqlServerCollection.Name)]
public class RateStoreTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 12, 0, 0, TimeSpan.Zero);

    private const int WindowMinutes = 15;
    private const int RowsPerPair = 10;

    /// <summary>Loads a clean table with <paramref name="rows"/> and runs the store against it.</summary>
    private async Task<Dictionary<string, StoredRate>> LoadAsync(
        IEnumerable<ExchangeRate> rows,
        int windowMinutes = WindowMinutes,
        int rowsPerPair = RowsPerPair
    )
    {
        await using var db = fixture.CreateContext();

        // Each test owns the table: these rows are global rather than tenant-scoped, so anything left
        // by a neighbouring test would quietly become part of a feed history.
        await db.ExchangeRates.ExecuteDeleteAsync();
        db.ExchangeRates.AddRange(rows);
        await db.SaveChangesAsync();

        var store = new RateStore(db, new FixedTimeProvider(Now));

        return await store.LoadAsync(windowMinutes, rowsPerPair, CancellationToken.None);
    }

    private static ExchangeRate Row(
        Provider provider,
        CurrencyCode code,
        decimal buy,
        int secondsAgo,
        string? sourceSymbol = null
    ) =>
        new()
        {
            Provider = provider,
            CurrencyCode = code,
            BuyingPrice = buy,
            SellingPrice = buy + 10m,
            QueryDate = Now.AddSeconds(-secondsAgo),
            RateDate = Now.AddSeconds(-secondsAgo),
            SourceSymbol = sourceSymbol,
        };

    private static string Key(Provider provider, CurrencyCode code) => RateStore.KeyFor(provider, code);

    [RequiresDockerFact]
    public async Task The_newest_row_in_the_window_is_the_one_returned()
    {
        var snapshot = await LoadAsync([
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4800m, secondsAgo: 60),
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3),
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4820m, secondsAgo: 30),
        ]);

        Assert.Equal(4850m, snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)].Latest.BuyingPrice);
    }

    /// <summary>
    /// Four symbols are published per kilogram and stored that way; everything downstream reads a gram.
    /// Both sides are rescaled, and the baseline is built from rescaled history — a kilo baseline against
    /// a gram reading would read as a 99.9 % crash.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_kilo_quoted_symbol_comes_back_per_gram_with_its_baseline()
    {
        var snapshot = await LoadAsync([
            Row(Provider.Harem, CurrencyCode.XAG_USD, 1960m, secondsAgo: 3, sourceSymbol: "GUMUSUSD"),
            Row(Provider.Harem, CurrencyCode.XAG_USD, 1950m, secondsAgo: 30, sourceSymbol: "GUMUSUSD"),
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3, sourceSymbol: "ALTIN"),
        ]);

        var silver = snapshot[Key(Provider.Harem, CurrencyCode.XAG_USD)];
        Assert.Equal(1.96m, silver.Latest.BuyingPrice);
        Assert.Equal(1.97m, silver.Latest.SellingPrice);
        Assert.Equal(1.95m, silver.Baseline);

        // A gram-quoted symbol is left exactly as stored.
        Assert.Equal(4850m, snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)].Latest.BuyingPrice);
    }

    [RequiresDockerFact]
    public async Task Rows_older_than_the_window_are_not_read_at_all()
    {
        // The freshness rule: past this age a price may not be charged, so it must not even arrive.
        var snapshot = await LoadAsync([Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 16 * 60)]);

        Assert.Empty(snapshot);
    }

    [RequiresDockerFact]
    public async Task Only_the_newest_n_rows_per_pair_are_read()
    {
        // The point of the rewrite: the window may hold hundreds of rows, and the read still costs n.
        var rows = Enumerable
            .Range(1, 200)
            .Select(i => Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4800m + i, secondsAgo: i * 3))
            .ToList();

        var snapshot = await LoadAsync(rows, rowsPerPair: 4);

        var stored = snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)];

        // Newest is 3 s old at 4801; the three behind it are 4802, 4803, 4804, whose median is 4803.
        Assert.Equal(4801m, stored.Latest.BuyingPrice);
        Assert.Equal(4803m, stored.Baseline);
    }

    [RequiresDockerFact]
    public async Task Each_feed_and_instrument_is_read_independently()
    {
        var snapshot = await LoadAsync([
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3),
            Row(Provider.Harem, CurrencyCode.GUMUS_TL, 52m, secondsAgo: 3),
            Row(Provider.Secondary, CurrencyCode.HAS_ALTIN, 4855m, secondsAgo: 3),
        ]);

        Assert.Equal(3, snapshot.Count);
        Assert.Equal(4850m, snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)].Latest.BuyingPrice);
        Assert.Equal(52m, snapshot[Key(Provider.Harem, CurrencyCode.GUMUS_TL)].Latest.BuyingPrice);
        Assert.Equal(4855m, snapshot[Key(Provider.Secondary, CurrencyCode.HAS_ALTIN)].Latest.BuyingPrice);
    }

    [RequiresDockerFact]
    public async Task A_feed_that_writes_nothing_is_simply_absent()
    {
        // The ordinary deployment has one feed. Nothing is invented for the other.
        var snapshot = await LoadAsync([Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3)]);

        Assert.False(snapshot.ContainsKey(Key(Provider.Secondary, CurrencyCode.HAS_ALTIN)));
    }

    [RequiresDockerFact]
    public async Task The_baseline_excludes_the_row_it_exists_to_judge()
    {
        var snapshot = await LoadAsync([
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 9700m, secondsAgo: 3),
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 6),
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 9),
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 12),
        ]);

        var stored = snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)];

        Assert.Equal(9700m, stored.Latest.BuyingPrice);
        Assert.Equal(4850m, stored.Baseline);
    }

    [RequiresDockerFact]
    public async Task A_single_row_leaves_no_baseline_rather_than_comparing_it_to_itself()
    {
        var snapshot = await LoadAsync([Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3)]);

        Assert.Null(snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)].Baseline);
    }

    [RequiresDockerFact]
    public async Task Ties_on_the_timestamp_are_broken_by_insertion_order()
    {
        // A batch written in one transaction shares a timestamp. Without a tiebreak the newest row
        // would vary between reads of identical data.
        var snapshot = await LoadAsync([
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4800m, secondsAgo: 3),
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3),
        ]);

        Assert.Equal(4850m, snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)].Latest.BuyingPrice);
    }

    [RequiresDockerFact]
    public async Task A_row_whose_code_the_enum_no_longer_has_is_skipped_and_the_rest_still_load()
    {
        // The external writer may keep sending the retired coin quotes. The column stores names, and
        // materialising "CEYREK_ESKI" would throw — failing every instrument in the shared snapshot, not
        // just the coin. The store must never select such a row.
        await using var db = fixture.CreateContext();

        await db.ExchangeRates.ExecuteDeleteAsync();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [ExchangeRates] ([Provider], [CurrencyCode], [SourceSymbol], [BuyingPrice], [SellingPrice], [RateDate], [QueryDate])
            VALUES (1, N'CEYREK_ESKI', N'CEYREK_ESKI', 10690, 10806, {Now}, {Now})
            """
        );
        db.ExchangeRates.Add(Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3));
        await db.SaveChangesAsync();

        var snapshot = await new RateStore(db, new FixedTimeProvider(Now)).LoadAsync(
            WindowMinutes,
            RowsPerPair,
            CancellationToken.None
        );

        Assert.Equal(2, await db.ExchangeRates.CountAsync());
        Assert.Equal(4850m, Assert.Single(snapshot).Value.Latest.BuyingPrice);
    }

    [RequiresDockerFact]
    public async Task The_reading_carries_the_symbol_it_was_read_from()
    {
        // The one part of the pipeline no price could reveal: a rate from the wrong symbol looks
        // exactly like a rate from the right one.
        var snapshot = await LoadAsync([
            Row(Provider.Harem, CurrencyCode.HAS_ALTIN, 4850m, secondsAgo: 3, sourceSymbol: "ALTIN"),
        ]);

        Assert.Equal("ALTIN", snapshot[Key(Provider.Harem, CurrencyCode.HAS_ALTIN)].Latest.SourceSymbol);
    }
}
