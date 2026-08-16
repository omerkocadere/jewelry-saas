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
    public async Task<Result> Handle(DeleteAiStudioInspirationCommand request, CancellationToken cancellationToken)
    {
        var inspiration = await dbContext.AiStudioInspirations.FirstOrDefaultAsync(
            i => i.Id == request.Id,
            cancellationToken
        );
        if (inspiration is null)
            return Result.Failure(AiStudioInspirationErrors.NotFound(request.Id));

        // The soft-delete interceptor turns this into a flag write. Tenant stars are left alone: they hang off a
        // hidden row and cost nothing, and dropping them would lose the tenant's preference on an undelete.
        dbContext.AiStudioInspirations.Remove(inspiration);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
