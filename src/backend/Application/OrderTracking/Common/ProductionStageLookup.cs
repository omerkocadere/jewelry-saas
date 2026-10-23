using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Common;

/// <summary>The stage a piece is moved to, as its step names it — the drawer's one piece and the list's ticked ones.</summary>
internal static class ProductionStageLookup
{
    /// <summary>
    /// The stage's name, or none when the stage is cleared. A retired stage keeps the lines already on it, and takes no
    /// new ones.
    /// </summary>
    public static async Task<Result<string?>> ActiveNameAsync(
        IApplicationDbContext context,
        int? stageId,
        CancellationToken cancellationToken
    )
    {
        if (stageId is not { } id)
            return Result.Success<string?>(null);

        var name = await context
            .ProductionStages.Where(s => s.Id == id && s.IsActive)
            .Select(s => s.Name)
            .FirstOrDefaultAsync(cancellationToken);
        return name is null ? Result.Failure<string?>(OrderTrackingErrors.StageNotFound) : Result.Success<string?>(name);
    }
}
