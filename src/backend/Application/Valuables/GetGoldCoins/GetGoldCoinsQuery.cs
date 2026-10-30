namespace KuyumSmart.Application.Valuables.GetGoldCoins;

/// <summary>One coin in the catalog, as the tender picker and the drawer screen read it.</summary>
/// <param name="Code">
/// The stable identifier the display name is looked up from, client-side, as <c>goldCoin.{Code}</c>.
/// Localizing here instead would mean a cache entry per language for eight rows that are proper
/// nouns in every one of them.
/// </param>
/// <param name="PureGoldGrams">
/// Has grams one piece counts for, as the market settles it — 1.605 for a çeyrek, not the 1.606664 its
/// metal assays to. Sent so a screen never derives it from weight and fineness itself.
/// </param>
/// <param name="IsActive">
/// False for a coin the tenant retired. Sent rather than filtered away: a picker hides these, but a
/// drawer that already holds one still has to name it.
/// </param>
public sealed record GoldCoinDto(
    int Id,
    string Code,
    decimal GramWeight,
    decimal Fineness,
    decimal PureGoldGrams,
    int DisplayOrder,
    bool IsActive
);

/// <summary>
/// The minted-coin catalog — çeyrek, yarım, tam, ata, beşibirlik and the rest.
/// </summary>
/// <remarks>
/// Global rather than tenant-scoped: a çeyrek weighs what it weighs.
///
/// <para><b>Retired coins are returned, flagged, not filtered out.</b> Filtering here looks right and
/// breaks the screens: the drawer resolves a coin's name from this list, so a balance holding a
/// retired coin would render as "unknown" — the tenant's own metal, unnamed. Hiding them from the
/// picker is the caller's job, and only the picker's.</para>
/// </remarks>
public sealed record GetGoldCoinsQuery : IQuery<IReadOnlyList<GoldCoinDto>>, ICacheableQuery
{
    IReadOnlyCollection<string>? ICacheableQuery.Tags => [CacheTags.GoldCoins];

    // No culture in the key, unlike the category catalog: the payload carries codes, and the names
    // are resolved on the client.
    string ICacheableQuery.CacheKey => "GetGoldCoinsQuery";
}

internal sealed class GetGoldCoinsQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetGoldCoinsQuery, IReadOnlyList<GoldCoinDto>>
{
    public async Task<Result<IReadOnlyList<GoldCoinDto>>> Handle(
        GetGoldCoinsQuery request,
        CancellationToken cancellationToken
    )
    {
        var coins = await context
            .GoldCoins.AsNoTracking()
            // Code is the stable tiebreaker: DisplayOrder is not unique, and ordering by it alone
            // reshuffles equal-order rows between requests.
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Code)
            .Select(c => new GoldCoinDto(
                c.Id,
                c.Code,
                c.GramWeight,
                c.Fineness,
                c.PureGoldGrams,
                c.DisplayOrder,
                c.IsActive
            ))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<GoldCoinDto>>(coins);
    }
}
