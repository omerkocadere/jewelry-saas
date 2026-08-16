using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Favorite;

/// <summary>
/// Stars or unstars one gallery inspiration for the CALLING tenant. Idempotent (an explicit target state, not a
/// toggle, so a retried or out-of-order request cannot flip it the wrong way).
///
/// <para>Unlike the asset favorite, this writes a join row rather than a flag: the gallery is shared, so "starred"
/// is a fact about a (tenant, inspiration) pair. The composite primary key makes a double-star impossible at the
/// database level, and un-starring is a hard delete — a star is a preference, not paid content.</para>
/// </summary>
public sealed record SetAiStudioInspirationFavoriteCommand(int Id, bool IsFavorite) : ICommand, ITenantScoped;

internal sealed class SetAiStudioInspirationFavoriteCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<SetAiStudioInspirationFavoriteCommand>
{
    public async Task<Result> Handle(
        SetAiStudioInspirationFavoriteCommand request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;

        // Starring a de-listed inspiration is refused: the tenant cannot see it, so a star on it could only come
        // from a stale page, and it would then sit invisible in their favorites forever.
        var exists = await dbContext.AiStudioInspirations.AnyAsync(
            i => i.Id == request.Id && i.IsActive,
            cancellationToken
        );
        if (!exists)
            return Result.Failure(AiStudioInspirationErrors.NotFound(request.Id));

        // No TenantId predicate — ITenantEntity means the global filter has already applied it.
        var existing = await dbContext.AiStudioInspirationFavorites.FirstOrDefaultAsync(
            f => f.InspirationId == request.Id,
            cancellationToken
        );

        // Already in the requested state — skip the write so a spam-clicked star stays cheap.
        if (request.IsFavorite == (existing is not null))
            return Result.Success();

        if (request.IsFavorite)
        {
            dbContext.AiStudioInspirationFavorites.Add(
                new AiStudioInspirationFavorite
                {
                    // TenantId is set explicitly rather than left to the interceptor: this handler already has it,
                    // and an explicit value is what the composite key is built from.
                    TenantId = tenantId,
                    InspirationId = request.Id,
                    FavoritedAt = timeProvider.GetUtcNow(),
                }
            );
        }
        else
        {
            dbContext.AiStudioInspirationFavorites.Remove(existing!);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
