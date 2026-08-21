using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Delete;

/// <summary>
/// Removes a curated inspiration from the gallery. SuperAdmin-only. Soft delete (the entity is
/// <c>FullAuditableEntity</c>), for two reasons: a curator's misclick must be recoverable, and jobs already
/// rendered from this row keep a resolvable <c>SourceInspirationId</c> instead of pointing at nothing.
///
/// <para>The S3 object is deliberately left in place. A soft-deleted row can be restored, and an object deleted
/// out from under it would restore as a broken image; the storage cost of a curated gallery is negligible next to
/// that. A hard purge, if it is ever wanted, belongs in a sweeper that deletes rows and objects together.</para>
/// </summary>
public sealed record DeleteAiStudioInspirationCommand(int Id) : ICommand;

internal sealed class DeleteAiStudioInspirationCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<DeleteAiStudioInspirationCommand>
{
    public Task<Result> Handle(DeleteAiStudioInspirationCommand request, CancellationToken cancellationToken)
    {
        // Transactional because removing the row and closing the gap it leaves are one unit: a delete that
        // committed without the renumber would leave the gallery with a hole, and then "position 3" is no longer
        // the third tile. Loaded inside the callback — the helper clears the change tracker before each attempt.
        return dbContext.ExecuteInTransactionAsync(
            async ct =>
            {
                var inspiration = await dbContext.AiStudioInspirations.FirstOrDefaultAsync(i => i.Id == request.Id, ct);
                if (inspiration is null)
                    return Result.Failure(AiStudioInspirationErrors.NotFound(request.Id));

                var vacated = inspiration.SortOrder;

                // The soft-delete interceptor turns this into a flag write. Tenant stars are left alone: they
                // hang off a hidden row and cost nothing, and dropping them would lose the tenant's preference
                // on an undelete.
                dbContext.AiStudioInspirations.Remove(inspiration);
                await dbContext.SaveChangesAsync(ct);

                // Close the gap. Runs AFTER the save so the global soft-delete filter has already hidden the
                // removed row — otherwise it would shift itself along with the rest. An undelete can therefore
                // land on a position another row now holds; harmless, because every ordering ends in Id and the
                // next move through this position renumbers the block anyway.
                await AiStudioInspirationSortOrder.CloseGapAsync(dbContext, vacated, ct);

                return Result.Success();
            },
            cancellationToken
        );
    }
}
