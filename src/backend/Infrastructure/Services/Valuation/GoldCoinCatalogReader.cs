using System.Collections.Frozen;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Infrastructure.Services.Valuation;

/// <inheritdoc cref="IGoldCoinCatalog" />
/// <remarks>
/// Through <see cref="ICacheService"/>, not HybridCache directly: the load reads through this request's
/// <c>DbContext</c>, and only <see cref="Caching.HybridCacheService"/> runs it inline on the caller's flow,
/// so the context outlives it (the reason is written there).
/// </remarks>
internal sealed class GoldCoinCatalogReader(IApplicationDbContext context, ICacheService cache) : IGoldCoinCatalog
{
    private const string CacheKey = "gold-coin-catalog";

    /// <summary>
    /// Request-scoped memo over the process-wide cache: a fiş asks for the catalog once per tender and
    /// once per item, and this keeps all of those on one lookup.
    /// </summary>
    private FrozenDictionary<int, GoldCoin>? _snapshot;

    public async Task<IReadOnlyDictionary<int, GoldCoin>> AllAsync(CancellationToken cancellationToken)
    {
        if (_snapshot is not null)
            return _snapshot;

        // HybridCache serializes via System.Text.Json, which cannot deserialize a FrozenDictionary
        // (it needs new() + Add()). Stored as Dictionary, frozen after retrieval — the same shape
        // ExchangeRateService uses for its snapshot.
        var coins = await cache.GetOrCreateAsync(
            CacheKey,
            async ct => await context.GoldCoins.AsNoTracking().ToDictionaryAsync(c => c.Id, ct),
            tags: [CacheTags.GoldCoins],
            cancellationToken: cancellationToken
        );

        _snapshot = coins.ToFrozenDictionary();
        return _snapshot;
    }

    public async Task<Result> EnsureKnownAsync(IEnumerable<int> coinIds, CancellationToken cancellationToken)
    {
        var known = await AllAsync(cancellationToken);

        return coinIds.FirstOrDefault(id => !known.ContainsKey(id)) is { } unknown and not 0
            ? Result.Failure(ValuableErrors.CoinNotFound(unknown))
            : Result.Success();
    }
}
