using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Stats;

/// <summary>The analytics lens: which card dimension the like-rate table groups by.</summary>
public enum StatsDimension
{
    /// <summary>Scene tile (26 rows) — the default, most actionable view.</summary>
    Scene = 0,

    /// <summary>Pose clause. Type-scoped by nature (a ring pose and a necklace pose are different lists),
    /// so the validator requires a JewelryType filter for this lens.</summary>
    Placement = 1,

    /// <summary>Composition role (Main/Detail/Styled/TopDown).</summary>
    Role = 2,

    Palette = 3,

    Lighting = 4,

    /// <summary>Scene card clause (the tile-internal arrangement variant).</summary>
    Props = 5,

    Channel = 6,

    JewelryType = 7,
}

/// <summary>One like-rate table row for a single dimension value.</summary>
/// <param name="Value">The dimension value (scene key, pose clause, enum name, …).</param>
/// <param name="Produced">Images born with this value — the denominator.</param>
/// <param name="LikedAssets">Distinct images that received at least one positive signal.</param>
/// <param name="LikeRatePercent">LikedAssets / Produced × 100 (0 when nothing produced).</param>
/// <param name="Deleted">Delete events — the negative signal, shown alongside.</param>
/// <param name="HasEnoughData">False below the minimum sample (30 produced) — the UI shows a
/// "not enough data" tag instead of a misleading percentage.</param>
public sealed record AiStudioLikeStatRow(
    string Value,
    int Produced,
    int LikedAssets,
    double LikeRatePercent,
    int Deleted,
    bool HasEnoughData
);

/// <summary>
/// SuperAdmin like-rate analytics over the append-only asset event log: for every value of the chosen
/// dimension, how many images were produced and how many of them earned a positive signal (favorite, link,
/// download, upscale, edit, reproduce). Cross-tenant by construction — the SuperAdmin caller has no TenantId,
/// so the global tenant filter does not constrain the log. Deliberately uncached: it is a rare admin read
/// and freshness beats latency here.
/// </summary>
public sealed record GetAiStudioLikeStatsQuery(
    StatsDimension Dimension,
    JewelryType? JewelryType = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null
) : IQuery<IReadOnlyList<AiStudioLikeStatRow>>;

internal sealed class GetAiStudioLikeStatsQueryHandler(IApplicationDbContext dbContext)
    : IQueryHandler<GetAiStudioLikeStatsQuery, IReadOnlyList<AiStudioLikeStatRow>>
{
    /// <summary>Below this many produced images a percentage is noise, not signal (dice-roll problem).</summary>
    private const int MinSample = 30;

    // A favorite that is later unfavorited still counts as "liked once" — the jeweler DID value it at some
    // point, and netting toggles out would punish honest curation. Deliberate MVP semantics.
    private static readonly AiStudioAssetEventType[] PositiveTypes =
    [
        AiStudioAssetEventType.Favorited,
        AiStudioAssetEventType.LinkedToProduct,
        AiStudioAssetEventType.Downloaded,
        AiStudioAssetEventType.Upscaled,
        AiStudioAssetEventType.EditSourced,
        AiStudioAssetEventType.ReproduceSourced,
    ];

    public async Task<Result<IReadOnlyList<AiStudioLikeStatRow>>> Handle(
        GetAiStudioLikeStatsQuery request,
        CancellationToken cancellationToken
    )
    {
        var events = dbContext
            .AiStudioAssetEvents.AsNoTracking()
            .WhereIf(request.From, e => e.OccurredAt >= request.From!.Value)
            .WhereIf(request.To, e => e.OccurredAt < request.To!.Value)
            .WhereIf(request.JewelryType, e => e.JewelryType == request.JewelryType!.Value);

        var rows = request.Dimension switch
        {
            StatsDimension.Scene => await AggregateAsync(events, e => e.SceneKey, cancellationToken),
            StatsDimension.Placement => await AggregateAsync(events, e => e.Placement, cancellationToken),
            StatsDimension.Role => await AggregateAsync(events, e => e.Role, cancellationToken),
            StatsDimension.Palette => await AggregateAsync(events, e => e.Palette, cancellationToken),
            StatsDimension.Lighting => await AggregateAsync(events, e => e.Lighting, cancellationToken),
            StatsDimension.Props => await AggregateAsync(events, e => e.Props, cancellationToken),
            StatsDimension.Channel => await AggregateAsync(events, e => e.Channel, cancellationToken),
            StatsDimension.JewelryType => await AggregateAsync(events, e => e.JewelryType, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(request), request.Dimension, "Unknown stats dimension."),
        };

        return Result.Success(rows);
    }

    private static async Task<IReadOnlyList<AiStudioLikeStatRow>> AggregateAsync<TKey>(
        IQueryable<AiStudioAssetEvent> events,
        System.Linq.Expressions.Expression<Func<AiStudioAssetEvent, TKey>> key,
        CancellationToken cancellationToken
    )
        where TKey : notnull
    {
        // One grouped query with three conditional aggregates (COUNT(CASE WHEN...) / COUNT(DISTINCT CASE
        // WHEN...)) instead of three separate round-trips merged in memory — EF Core 10 translates all three
        // shapes, including the conditional-distinct "liked" count, to a single SQL Server GROUP BY. Every key
        // with ANY event (produced, liked, or deleted) falls out of the one GroupBy for free, so no separate
        // key-union step is needed either.
        var results = await events
            .GroupBy(key)
            .Select(g => new
            {
                g.Key,
                Produced = g.Count(e => e.EventType == AiStudioAssetEventType.Produced),
                Deleted = g.Count(e => e.EventType == AiStudioAssetEventType.Deleted),
                Liked = g.Where(e => PositiveTypes.Contains(e.EventType)).Select(e => e.AssetId).Distinct().Count(),
            })
            .ToListAsync(cancellationToken);

        return
        [
            .. results
                .Select(r => new AiStudioLikeStatRow(
                    r.Key.ToString() ?? string.Empty,
                    r.Produced,
                    r.Liked,
                    r.Produced == 0 ? 0 : Math.Round(r.Liked * 100.0 / r.Produced, 1),
                    r.Deleted,
                    r.Produced >= MinSample
                ))
                .OrderByDescending(r => r.Produced),
        ];
    }
}
