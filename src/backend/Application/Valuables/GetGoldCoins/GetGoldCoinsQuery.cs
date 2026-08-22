namespace KuyumSmart.Application.Valuables.GetGoldCoins;

/// <summary>One coin in the catalog, as the tender picker and the drawer screen read it.</summary>
/// <param name="Code">
/// The stable identifier the display name is looked up from, client-side, as <c>goldCoin.{Code}</c>.
/// Localizing here instead would mean a cache entry per language for eight rows that are proper
/// nouns in every one of them.
/// </param>
/// <param name="PureGoldGrams">Fine gold in one piece. Sent so a screen never multiplies weight by fineness itself.</param>
public sealed record GoldCoinDto(
    int Id,
    string Code,
    decimal GramWeight,
    decimal Fineness,
    decimal PureGoldGrams,
    int DisplayOrder
);

/// <summary>
/// The minted-coin catalog — çeyrek, yarım, tam, ata, beşibirlik and the rest.
/// </summary>
/// <remarks>
/// Global rather than tenant-scoped: a çeyrek weighs what it weighs. Retired coins are left out — a
/// picker that offers them invites a drawer row for a coin the shop no longer trades — but the rows
/// stay in the database, because a drawer that already holds one still has to name it.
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
            .Where(c => c.IsActive)
            // Code is the stable tiebreaker: DisplayOrder is not unique, and ordering by it alone
            // reshuffles equal-order rows between requests.
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Code)
            .Select(c => new GoldCoinDto(
                c.Id,
                c.Code,
                c.GramWeight,
                c.Fineness,
                c.GramWeight * c.Fineness,
                c.DisplayOrder
            ))
            .ToListAsync(cancellationToken);

        return Result.Success<IReadOnlyList<GoldCoinDto>>(coins);
    }
}
