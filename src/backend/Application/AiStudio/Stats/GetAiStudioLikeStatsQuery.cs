using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Events;

namespace KuyumSmart.Application.AiStudio.Stats;

/// <summary>The analytics lens: which card dimension the like-rate table groups by.</summary>
public enum StatsDimension
{
    /// <summary>Creative direction key — the default, most actionable view.</summary>
    Direction = 0,

    Channel = 2,

    JewelryType = 3,
}

/// <summary>One like-rate table row for a single dimension value.</summary>
/// <param name="Value">The dimension value (scene key, pose clause, enum name, …).</param>
/// <param name="Produced">Images born with this value — the denominator.</param>
/// <param name="LikedAssets">Distinct images that received at least one positive signal.</param>
/// <param name="LikeRatePercent">LikedAssets / Produced × 100 (0 when nothing produced).</param>
/// <param name="Deleted">Delete events — the negative signal, shown alongside.</param>
/// <param name="ProductChanged">Distinct images the jeweler flagged as "product came out wrong" (spec §10) —
/// the negative-fidelity signal. Counted per image, not per click: the report is a repeatable menu action, so
/// two reports on one image are one broken image.</param>
/// <param name="ProductChangedRatePercent">ProductChanged / Produced × 100 (0 when nothing produced) — the
/// actionable "break rate" this signal exists to measure; a high value means the direction/intent/type/channel
/// tends to distort the product and needs prompt/direction work.</param>
/// <param name="HasEnoughData">False below the minimum sample (30 produced) — the UI shows a
/// "not enough data" tag instead of a misleading percentage.</param>
public sealed record AiStudioLikeStatRow(
    string Value,
    int Produced,
    int LikedAssets,
    double LikeRatePercent,
    int Deleted,
    int ProductChanged,
    double ProductChangedRatePercent,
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
            StatsDimension.Direction => await AggregateAsync(events, e => e.CreativeDirectionKey, cancellationToken),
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
        // One grouped query with four conditional aggregates (COUNT(CASE WHEN...) / COUNT(DISTINCT CASE
        // WHEN...)) instead of four separate round-trips merged in memory — EF Core 10 translates all four
        // shapes, including the conditional-distinct counts, to a single SQL Server GROUP BY. Every key
        // with ANY event (produced, liked, or deleted) falls out of the one GroupBy for free, so no separate
        // key-union step is needed either.
        //
        // Produced/Deleted are counted raw because they are structurally once-per-asset (the system writes
        // them on birth and on delete). "Liked" and "ProductChanged" are counted DISTINCT BY ASSET because
        // both are jeweler-triggered and therefore repeatable — ProductChanged is a plain menu action with
        // no server-side dedup key, so a double-click appends a second row. Counting those raw would let
        // ProductChangedRatePercent exceed 100% and overstate the break rate that drives prompt work.
        var results = await events
            .GroupBy(key)
            .Select(g => new
            {
                g.Key,
                Produced = g.Count(e => e.EventType == AiStudioAssetEventType.Produced),
                Deleted = g.Count(e => e.EventType == AiStudioAssetEventType.Deleted),
                ProductChanged = g.Where(e => e.EventType == AiStudioAssetEventType.ProductChanged)
                    .Select(e => e.AssetId)
                    .Distinct()
                    .Count(),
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
                    r.ProductChanged,
                    r.Produced == 0 ? 0 : Math.Round(r.ProductChanged * 100.0 / r.Produced, 1),
                    r.Produced >= MinSample
                ))
                .OrderByDescending(r => r.Produced),
        ];
    }
}
