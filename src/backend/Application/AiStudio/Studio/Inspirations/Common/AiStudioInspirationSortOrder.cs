namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;

/// <summary>
/// Keeps <see cref="Domain.AiStudio.Studio.Inspirations.AiStudioInspiration.SortOrder"/> dense and 1-based across
/// insert, move, and delete — the one invariant that Promote, Update, and Delete each have to maintain for
/// "position N" to keep meaning the Nth tile. All three are the same operation, shifting a half-open range of rows
/// by ±1; this is that one primitive with three call shapes, not three separately hand-written ones.
///
/// <para>Every method here must run inside the same transaction as the write it accompanies — see
/// <see cref="Extensions.DbContextTransactionExtensions.ExecuteInTransactionAsync"/> — and, for a delete, only
/// after the removed row's own <c>SaveChangesAsync</c> so the soft-delete filter has already hidden it; otherwise
/// it would shift itself along with the rest.</para>
/// </summary>
internal static class AiStudioInspirationSortOrder
{
    /// <summary>Makes room at position 1 for a row about to be inserted there. The update is unconditional — every
    /// row qualifies, since every row sits at or below the position being vacated.</summary>
    public static Task ShiftForInsertAtFrontAsync(
        IApplicationDbContext dbContext,
        CancellationToken cancellationToken
    ) =>
        dbContext.AiStudioInspirations.ExecuteUpdateAsync(
            s => s.SetProperty(i => i.SortOrder, i => i.SortOrder + 1),
            cancellationToken
        );

    /// <summary>Closes the gap a removed row leaves at <paramref name="vacated"/>. Every row below it moves up by
    /// one.</summary>
    public static Task CloseGapAsync(IApplicationDbContext dbContext, int vacated, CancellationToken cancellationToken) =>
        dbContext
            .AiStudioInspirations.Where(i => i.SortOrder > vacated)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.SortOrder, i => i.SortOrder - 1), cancellationToken);

    /// <summary>Shifts the block a moved row passes over, from <paramref name="current"/> to
    /// <paramref name="target"/>, leaving a single-position hole at <paramref name="target"/> for the caller to
    /// drop the moved row into. The caller is responsible for skipping the call when the two are already equal —
    /// this method does not check.</summary>
    public static Task ShiftForMoveAsync(
        IApplicationDbContext dbContext,
        int current,
        int target,
        CancellationToken cancellationToken
    )
    {
        // Moving DOWN is not the mirror image by accident: without flipping the delta, 2 -> 4 would leave two rows
        // sharing position 4.
        var (lower, upper, delta) = target < current ? (target, current - 1, 1) : (current + 1, target, -1);

        return dbContext
            .AiStudioInspirations.Where(i => i.SortOrder >= lower && i.SortOrder <= upper)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.SortOrder, i => i.SortOrder + delta), cancellationToken);
    }
}
