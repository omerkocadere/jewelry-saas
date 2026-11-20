using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A piece as the delete of its stage leaves it, put there directly by the tests that read such a piece.</summary>
internal static class RetiredStages
{
    /// <summary>
    /// Writes <paramref name="stageName"/> on the piece and takes its stage off, as deleting the stage does (the line
    /// has no setter for it, and none belongs to the domain: only the delete writes the name).
    /// </summary>
    public static Task OnDeletedStageAsync(this ApplicationDbContext db, int lineId, string stageName) =>
        db.Set<TrackedOrderLine>()
            .IgnoreAutoIncludes()
            .Where(l => l.Id == lineId)
            .ExecuteUpdateAsync(set =>
                set.SetProperty(l => l.RetiredStageName, stageName).SetProperty(l => l.ProductionStageId, (int?)null)
            );
}
