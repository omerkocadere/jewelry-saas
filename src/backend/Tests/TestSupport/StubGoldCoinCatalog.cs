using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>The sarrafiye catalog as a fixed dictionary — no cache and no database behind it.</summary>
/// <remarks>
/// The catalog is global, seeded and effectively immutable, so a test that needs one coin to exist
/// should not have to stand up the cache the real reader memoises through.
/// </remarks>
internal sealed class StubGoldCoinCatalog(IReadOnlyDictionary<int, GoldCoin> coins) : IGoldCoinCatalog
{
    /// <summary>A catalog holding nothing — for the paths that never reach a coin.</summary>
    public static StubGoldCoinCatalog Empty => new(new Dictionary<int, GoldCoin>());

    /// <summary>A catalog of exactly one coin, by its id.</summary>
    public static StubGoldCoinCatalog Holding(GoldCoin coin) => new(new Dictionary<int, GoldCoin> { [coin.Id] = coin });

    public Task<IReadOnlyDictionary<int, GoldCoin>> AllAsync(CancellationToken cancellationToken) =>
        Task.FromResult(coins);

    public Task<Result> EnsureKnownAsync(IEnumerable<int> coinIds, CancellationToken cancellationToken) =>
        Task.FromResult(
            coinIds.FirstOrDefault(id => !coins.ContainsKey(id)) is var unknown && unknown > 0
                ? Result.Failure(ValuableErrors.CoinNotFound(unknown))
                : Result.Success()
        );
}
