using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// The gold-coin catalog, read once instead of per request.
/// </summary>
/// <remarks>
/// <para>A global, seeded, effectively immutable table — coins are mint specifications, and the only
/// thing that writes them is the startup seeder. Three list mappers and five write paths were each
/// querying it themselves, which put a full table read on the ⭐ "kasamda ne var" screen, every vault
/// card, every transfer page and every count sheet.</para>
///
/// <para>Cached under <see cref="CacheTags.GoldCoins"/>, the same tag
/// <c>GetGoldCoinsQuery</c> already publishes, so a corrected weight reaching the table reaches this
/// too.</para>
/// </remarks>
public interface IGoldCoinCatalog
{
    /// <summary>Every coin by id.</summary>
    Task<IReadOnlyDictionary<int, GoldCoin>> AllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Confirms every coin an incoming payload names actually exists.
    /// </summary>
    /// <returns>
    /// <see cref="ValuableErrors.CoinNotFound"/> for the first unknown id. A coin id that is
    /// well-formed and names nothing would otherwise reach a drawer as a balance row no count sheet
    /// and no valuation can ever resolve.
    /// </returns>
    Task<Result> EnsureKnownAsync(IEnumerable<int> coinIds, CancellationToken cancellationToken);
}
