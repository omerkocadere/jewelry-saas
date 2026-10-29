using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Reports.Common;

/// <summary>What a report needs to know of a coin a fiş line names: its catalog code and its hallmark.</summary>
/// <param name="Code"><c>GoldCoin.Code</c> — the client names the coin from it, in the reader's language.</param>
/// <param name="Purity">The karat its fineness is, or <c>null</c> for a fineness no hallmark carries.</param>
internal readonly record struct SoldCoin(string Code, Karat? Purity);

/// <summary>
/// The three small catalogs a sold line is named from: a category's code, a coin's code and hallmark, a
/// store's name.
/// </summary>
/// <remarks>
/// <para>Read whole, once a request, rather than joined into every grouping: the first two are global
/// catalogs of a few dozen rows and the third is a handful. Names of deleted stores too — their fişler
/// are still sales. The stores are the scope's: a shop's own, or every shop's for the platform, whose
/// report lists every shop's sales.</para>
///
/// <para><b>The coins are not read here at all.</b> They come off <see cref="IGoldCoinCatalog"/>, which
/// the counter, the drawers and the count sheets already share: the table is written by the seeder
/// alone, and a report that read it again for itself was the query that catalog exists to stop.</para>
/// </remarks>
internal sealed record SoldCatalogs(
    IReadOnlyDictionary<int, string> CategoryCodes,
    IReadOnlyDictionary<int, SoldCoin> Coins,
    IReadOnlyDictionary<int, string> StoreNames
)
{
    // Awaited one after another: IApplicationDbContext is scoped and not thread-safe.
    public static async Task<SoldCatalogs> LoadAsync(
        IApplicationDbContext dbContext,
        IGoldCoinCatalog coinCatalog,
        CancellationToken cancellationToken
    )
    {
        // Two columns of each, selected before they are keyed: left to the dictionary's own selectors, the
        // whole row would be fetched to read a code off it.
        var categoryCodes = await dbContext
            .Categories.AsNoTracking()
            .Select(c => new { c.Id, c.Code })
            .ToDictionaryAsync(c => c.Id, c => c.Code, cancellationToken);

        var storeNames = await (dbContext.DataScope.IsPlatform ? dbContext.Stores.AcrossShops() : dbContext.Stores)
            .AsNoTracking()
            .WithDeleted()
            .Select(s => new { s.Id, s.Name })
            .ToDictionaryAsync(s => s.Id, s => s.Name ?? string.Empty, cancellationToken);

        var coins = await coinCatalog.AllAsync(cancellationToken);

        return new SoldCatalogs(
            categoryCodes,
            coins.ToDictionary(c => c.Key, c => new SoldCoin(c.Value.Code, SoldGoods.KaratOf(c.Value.Fineness))),
            storeNames
        );
    }
}

/// <summary>
/// How a sold line is named and hallmarked when the line itself does not say — the two things a coin
/// leaves to its catalog row.
/// </summary>
/// <remarks>
/// One place, asked by the twelve-month series, the period lists and the list of sold lines alike, so a
/// çeyrek cannot be 22 ayar in one of them and unmarked in another.
/// </remarks>
internal static class SoldGoods
{
    /// <summary>
    /// The server's label for what was sold: a category's code, a coin's code, or nothing — a bar and
    /// hurda are named by their kind alone, which the client already has.
    /// </summary>
    public static string Label(
        int? categoryId,
        int? goldCoinId,
        IReadOnlyDictionary<int, string> categoryCodes,
        IReadOnlyDictionary<int, SoldCoin> coins
    )
    {
        if (categoryId is { } category)
            return categoryCodes.GetValueOrDefault(category, string.Empty);

        return goldCoinId is { } coin && coins.TryGetValue(coin, out var facts) ? facts.Code : string.Empty;
    }

    /// <summary>
    /// The hallmark a line sold at: its own, or its coin's.
    /// </summary>
    /// <remarks>
    /// A fiş line carries a karat for a shelf piece, a bar and hurda. A coin's line carries none — the
    /// coin is its own identity — so the karat is read off the catalog, or two çeyrek would be listed
    /// beside the watches as pieces with no ayar at all.
    /// </remarks>
    public static Karat? Purity(Karat? purity, int? goldCoinId, IReadOnlyDictionary<int, SoldCoin> coins) =>
        purity ?? (goldCoinId is { } coin && coins.TryGetValue(coin, out var facts) ? facts.Purity : null);

    /// <summary>The gold karat a fineness is the hallmark of — 0,916 is 22 ayar — or <c>null</c>.</summary>
    public static Karat? KaratOf(decimal fineness) =>
        KaratFineness.GoldKarats.Where(k => k.GetFineness() == fineness).Select(k => (Karat?)k).FirstOrDefault();
}
