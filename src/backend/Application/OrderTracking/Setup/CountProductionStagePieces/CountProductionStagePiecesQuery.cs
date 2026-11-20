using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.CountProductionStagePieces;

/// <summary>
/// What the delete's confirmation says. Both are pieces as the list ticks them — lines, not the report's quantities.
/// </summary>
/// <param name="Pieces">The pieces standing on the stages.</param>
/// <param name="OnOpenOrders">Of those, the ones on orders still open.</param>
public sealed record StagePiecesDto(int Pieces, int OnOpenOrders);

/// <summary>
/// Counts the pieces standing on production stages and, of those, the ones on open orders — read only when the
/// delete's confirmation opens, not with every setup read.
/// </summary>
public sealed record CountProductionStagePiecesQuery(IReadOnlyList<int> StageIds)
    : IQuery<StagePiecesDto>,
        ITenantScoped;

internal sealed class CountProductionStagePiecesQueryHandler(IApplicationDbContext context)
    : IQueryHandler<CountProductionStagePiecesQuery, StagePiecesDto>
{
    public async Task<Result<StagePiecesDto>> Handle(
        CountProductionStagePiecesQuery request,
        CancellationToken cancellationToken
    )
    {
        var ids = request.StageIds.ToArray();
        var counts = await context
            .TrackedOrders.SelectMany(o => o.Lines, (o, l) => new { o.Status, l.ProductionStageId })
            .Where(l => ids.Contains(l.ProductionStageId!.Value))
            .GroupBy(_ => 1)
            .Select(g => new { Pieces = g.Count(), Open = g.Count(l => l.Status == TrackedOrderStatus.Open) })
            .FirstOrDefaultAsync(cancellationToken);

        return new StagePiecesDto(counts?.Pieces ?? 0, counts?.Open ?? 0);
    }
}
