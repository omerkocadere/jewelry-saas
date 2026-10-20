using System.ComponentModel;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using Microsoft.Extensions.Caching.Hybrid;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>Whose orders a search reads, over which days, in which parcel state.</summary>
/// <param name="Period">The days searched; null for every order the shop has.</param>
internal sealed record IkasSearchScope(IkasCredentials Credentials, IkasOrderPeriod? Period, string? PackageStatus);

/// <summary>The orders a search found, best match first.</summary>
/// <param name="ScanLimit">Null when every match of the word ikas was asked for was read; else how many were.</param>
/// <param name="ReadBackTo">
/// When the reading stopped short, the oldest order it reached: every match placed after it was read, and a period that
/// starts at or before it may hold more than were found. Null when nothing was cut off — and when no order read carried a
/// date, which leaves every period a floor.
/// </param>
internal sealed record IkasSearchMatches(List<WireOrder> Orders, int? ScanLimit, DateTimeOffset? ReadBackTo);

/// <summary>
/// A search's every match, read from ikas and ranked here — ikas sorts by date only, and "4545" means order #4545 before
/// any phone that holds it.
/// </summary>
/// <remarks>
/// <para>ikas is asked for one word. Of several, the one in the fewest orders is counted first in one call
/// (<see cref="IkasSearchText.CountedWords"/>), so "gmail ayse" reads the few Ayşes rather than hundreds of gmail
/// addresses; the other words are matched here, and a counted word in no order ends the search.</para>
/// <para>Every page of that word is read, at once, up to <see cref="MaxScannedPages"/> — each a call against the
/// shop's budget at ikas, which <see cref="IkasCallBudget"/> keeps — and where the reading stopped is said, never left
/// for the list to look complete.</para>
/// <para><b>A search's ranked rows are kept for its later pages</b>, in L1 only
/// (<see cref="HybridCacheEntryFlags.DisableDistributedCache"/>), so turning Redis on never writes a customer's name to it,
/// and keyed by <see cref="IkasCredentials.CacheScope"/> — the shop, and credentials that change on every connect.</para>
/// </remarks>
internal sealed class IkasSearchReader(IkasAdminApi api, HybridCache cache, IOptions<IkasOptions> options)
{
    /// <summary>
    /// The pages one search may read. 2,000 matches of the rarest word: only a search whose every word is in thousands of
    /// orders — or one short word, a fragment of many phones — gets there, and then the result says where it stopped.
    /// </summary>
    public const int MaxScannedPages = 10;

    /// <summary>The most matches one search reads — what a list holds at most, and so what a period's count can show.</summary>
    public const int ScanCap = MaxScannedPages * IkasVariables.PageLimit;

    private readonly IkasOptions _options = options.Value;

    /// <summary>
    /// A search's every match as the rows the list shows, best first — the reading its pages are cut from.
    /// </summary>
    /// <remarks>
    /// Sealed and <see cref="ImmutableObjectAttribute">immutable</see>, so HybridCache keeps this instance rather than a
    /// serialized copy: the broadest reading is two thousand rows, past the payload size it would serialize.
    /// </remarks>
    [ImmutableObject(true)]
    public sealed record RankedRows(IReadOnlyList<IkasOrderListItemDto> Rows, int? ScanLimit);

    /// <summary>
    /// A search's rows. The first page reads ikas — it is the question asked, or a refresh — and keeps that reading for
    /// <see cref="IkasOptions.SearchLifetime"/>; the pages after it are cut from the reading, so paging through a search,
    /// or scrolling it on a phone, costs ikas nothing. A later page that finds no reading makes one. A failure is never
    /// kept: the factory throws it rather than returning it.
    /// </summary>
    public async Task<Result<RankedRows>> RankedRowsAsync(
        IkasSearchScope scope,
        IkasSearchText text,
        bool fresh,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await cache.GetOrCreateAsync(
                SearchKey(scope, text),
                (Reader: this, Scope: scope, Text: text),
                static async (state, token) =>
                {
                    var matches = await state.Reader.MatchingOrdersAsync(state.Scope, state.Text, token);
                    return matches.IsSuccess
                        ? new RankedRows(
                            [.. matches.Value.Orders.Select(o => Found(o, state.Text))],
                            matches.Value.ScanLimit
                        )
                        : throw new IkasFaultException(matches.Error);
                },
                new HybridCacheEntryOptions
                {
                    Expiration = _options.SearchLifetime,
                    LocalCacheExpiration = _options.SearchLifetime,
                    Flags = fresh
                        ? HybridCacheEntryFlags.DisableDistributedCache | HybridCacheEntryFlags.DisableLocalCacheRead
                        : HybridCacheEntryFlags.DisableDistributedCache,
                },
                cancellationToken: cancellationToken
            );
        }
        catch (IkasFaultException fault)
        {
            return Result.Failure<RankedRows>(fault.Error);
        }
    }

    /// <summary>
    /// The orders that carry every typed word, best match first: the rarest word's every page, the other words matched
    /// here, then ranked as <see cref="IkasSearchText.Rank"/> says, newest first within each rank.
    /// </summary>
    public async Task<Result<IkasSearchMatches>> MatchingOrdersAsync(
        IkasSearchScope scope,
        IkasSearchText text,
        CancellationToken cancellationToken
    )
    {
        var sent = text.Words[0];
        int? total = null;
        if (text.NeedsLocalMatch)
        {
            var counted = await CountWordsAsync(scope, text, cancellationToken);
            if (counted.IsFailure)
                return Result.Failure<IkasSearchMatches>(counted.Error);

            var (rarest, count) = counted.Value.MinBy(word => word.Count);
            if (count == 0)
                return new IkasSearchMatches([], ScanLimit: null, ReadBackTo: null);
            (sent, total) = (rarest, count);
        }

        var read = await ReadEveryPageAsync(scope, sent, total, cancellationToken);
        if (read.IsFailure)
            return Result.Failure<IkasSearchMatches>(read.Error);

        var ranked = read
            .Value.Orders.Select(o =>
                (
                    Order: o,
                    Rank: text.Rank(
                        sent,
                        o.OrderNumber,
                        $"{o.Customer?.FullName} {o.BillingAddress?.FirstName} {o.BillingAddress?.LastName} {o.BillingAddress?.Company}",
                        o.Customer?.Email,
                        o.Customer?.Phone
                    )
                )
            )
            .Where(match => match.Rank is not null)
            // OrderBy is stable: within a rank the orders keep ikas's newest-first.
            .OrderBy(match => match.Rank)
            .Select(match => match.Order)
            .ToList();

        return read.Value with
        {
            Orders = ranked,
        };
    }

    /// <summary>A search's row, saying where it matched when the row cannot show it.</summary>
    private static IkasOrderListItemDto Found(WireOrder order, IkasSearchText text)
    {
        var item = IkasOrderMapper.ToListItem(order);
        return item with
        {
            MatchedOn = text.HiddenMatch(item.OrderNumber, item.CustomerName, item.CustomerPhone, item.CustomerEmail),
        };
    }

    /// <summary>One shop's question: its days, its parcel state and its words, folded — never another shop's or period's.</summary>
    private static string SearchKey(IkasSearchScope scope, IkasSearchText text) =>
        $"marketplace:ikas:search:{scope.Credentials.CacheScope}:{scope.Period?.From.ToUnixTimeMilliseconds()}"
        + $":{scope.Period?.To.ToUnixTimeMilliseconds()}:{scope.PackageStatus}:{string.Join(' ', text.Words)}";

    /// <summary>
    /// Every page ikas holds for one word, newest first, up to <see cref="MaxScannedPages"/>, asked for at once — ten pages
    /// one after another would keep the screen waiting. How many there are is <paramref name="total"/> when the word was
    /// counted already; else the first page says, and the rest follow it.
    /// </summary>
    private async Task<Result<IkasSearchMatches>> ReadEveryPageAsync(
        IkasSearchScope scope,
        string word,
        int? total,
        CancellationToken cancellationToken
    )
    {
        WireOrderPage? first = null;
        if (total is null)
        {
            var firstRead = await ReadPageAsync(scope, word, page: 1, cancellationToken);
            if (firstRead.IsFailure)
                return Result.Failure<IkasSearchMatches>(firstRead.Error);

            first = firstRead.Value;
            total = first?.Count ?? 0;
        }

        var pages = Math.Min((total.Value + IkasVariables.PageLimit - 1) / IkasVariables.PageLimit, MaxScannedPages);
        var next = first is null ? 1 : 2;
        var rest = await Task.WhenAll(
            Enumerable
                .Range(next, Math.Max(0, pages - next + 1))
                .Select(page => ReadPageAsync(scope, word, page, cancellationToken))
        );

        var orders = new List<WireOrder>(first?.Data ?? []);
        foreach (var page in rest)
        {
            if (page.IsFailure)
                return Result.Failure<IkasSearchMatches>(page.Error);
            orders.AddRange(page.Value?.Data ?? []);
        }

        // An order placed while the pages were read shifts them by one; never list the same order twice.
        List<WireOrder> distinct = [.. orders.DistinctBy(o => o.Id)];
        return total > ScanCap
            ? new IkasSearchMatches(distinct, ScanCap, distinct.Min(o => IkasOrderMapper.Instant(o.OrderedAt)))
            : new IkasSearchMatches(distinct, ScanLimit: null, ReadBackTo: null);
    }

    private async Task<Result<WireOrderPage?>> ReadPageAsync(
        IkasSearchScope scope,
        string word,
        int page,
        CancellationToken cancellationToken
    )
    {
        var result = await api.QueryAsync<ListOrderData>(
            scope.Credentials,
            IkasGraphQlDocuments.ListOrders,
            IkasVariables.List(scope.Period, scope.PackageStatus, word, page, IkasVariables.PageLimit),
            "searchOrders",
            cancellationToken
        );
        return result.IsFailure ? Result.Failure<WireOrderPage?>(result.Error) : result.Value.ListOrder;
    }

    /// <summary>
    /// How many orders each counted word is found in, over the search's days and parcel state — one call, with a search
    /// at ikas for each word, which is why only <see cref="IkasSearchText.CountedWords"/> are counted.
    /// </summary>
    private async Task<Result<List<(string Word, int Count)>>> CountWordsAsync(
        IkasSearchScope scope,
        IkasSearchText text,
        CancellationToken cancellationToken
    )
    {
        var words = text.CountedWords;
        var variables = new Dictionary<string, object?>
        {
            ["orderedAt"] = scope.Period is null ? null : IkasVariables.OrderedAt(scope.Period),
            ["orderPackageStatus"] = IkasVariables.PackageStatus(scope.PackageStatus),
        };
        for (var i = 0; i < words.Count; i++)
            variables[$"w{i}"] = words[i];

        var counts = await api.ReadCountsAsync(
            scope.Credentials,
            IkasGraphQlDocuments.CountWords(words.Count),
            variables,
            "w",
            words.Count,
            "countWords",
            cancellationToken
        );
        return counts.IsFailure
            ? Result.Failure<List<(string Word, int Count)>>(counts.Error)
            : words.Zip(counts.Value).ToList();
    }
}
