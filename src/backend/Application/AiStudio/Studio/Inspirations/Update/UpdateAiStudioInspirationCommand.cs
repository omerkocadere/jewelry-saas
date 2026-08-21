using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Application.AiStudio.Studio.Rendering;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Update;

/// <summary>
/// Edits a curated inspiration — caption, internal note, gallery position, and the free-text direction its
/// recipe carries. SuperAdmin-only. The IMAGE stays immutable: replacing it would silently change what every
/// tenant who already rendered from this row was shown.
///
/// <para><b><see cref="UserDirection"/> is the one part of the recipe that is editable, and it is editable
/// because this is the only screen that can review it.</b> It is the source jeweler's own words, carried
/// forward by reproduce as a quality feature — the look is not the look without it. Editing it is safe here
/// for one reason only: <c>AiStudioInspirationOptions.ShowcaseTenantId</c> makes every promotable asset the
/// platform's OWN, so the text being edited is never another jeweler's. Widen that option and this field
/// becomes a disclosure surface again — the two move together, exactly as <c>SourceAssetKey</c> does.</para>
///
/// <para>Note what it does NOT change: the tile's picture. A curator who rewrites the direction is tuning what
/// "generate one like this" produces from here on, not what the tile shows — so a heavy edit can leave the two
/// describing different looks. That is the curator's call to make, and the reason the field sits on the screen
/// where the tile is visible beside it.</para>
///
/// <para><see cref="SortOrder"/> is an absolute position, not a nudge. Moving a row to position N renumbers the
/// block it passes over so the gallery stays gap-free — see the handler for the two directions and the entity
/// for why density is the invariant worth paying for.</para>
/// </summary>
/// <param name="SortOrder">Target position, 1-based. Clamped to the gallery's length, so a number past the end
/// parks the row last rather than failing or opening a hole.</param>
/// <param name="UserDirection">Free-text direction folded into every render started from this inspiration.
/// Blank clears it.</param>
public sealed record UpdateAiStudioInspirationCommand(
    int Id,
    string? Title,
    string? Note,
    int SortOrder,
    string? UserDirection
) : ICommand;

internal sealed class UpdateAiStudioInspirationCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateAiStudioInspirationCommand>
{
    public Task<Result> Handle(UpdateAiStudioInspirationCommand request, CancellationToken cancellationToken)
    {
        // Transactional because a move is two writes — the block shift and the moved row — and half of that
        // applied is a gallery with a duplicate or a hole in it. The entity is loaded INSIDE the callback on
        // purpose: the helper clears the change tracker before each attempt, so anything loaded outside would be
        // detached on a retry.
        return dbContext.ExecuteInTransactionAsync(
            async ct =>
            {
                var inspiration = await dbContext.AiStudioInspirations.FirstOrDefaultAsync(
                    i => i.Id == request.Id,
                    ct
                );
                if (inspiration is null)
                    return Result.Failure(AiStudioInspirationErrors.NotFound(request.Id));

                // Blank clears both — the curator dropping a caption is an edit, not an omission.
                inspiration.Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
                inspiration.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

                // Rewrites only this one field of the recipe; everything else in it is frozen at promotion.
                // An unparseable recipe is left alone rather than replaced: overwriting unreadable JSON would
                // destroy the rest of the recipe to save one string. Same tolerance the promote path has always
                // had — but only for a BLANK direction, where there is nothing to write anyway. A curator who
                // actually typed a direction gets told it couldn't be saved rather than a silent no-op behind a
                // success toast; see AiStudioInspirationErrors.RecipeUnreadable.
                var recipe = RenderRecipe.FromJson(inspiration.RecipeJson);
                var direction = string.IsNullOrWhiteSpace(request.UserDirection)
                    ? null
                    : request.UserDirection.Trim();
                if (recipe is not null)
                {
                    inspiration.RecipeJson = (recipe with { UserDirection = direction }).ToJson();
                }
                else if (direction is not null)
                {
                    return Result.Failure(AiStudioInspirationErrors.RecipeUnreadable(request.Id));
                }

                // Skipped entirely when the submitted position already matches the stored one — the common case,
                // since the edit form seeds from the row itself, so a title/note-only save costs no extra query.
                var current = inspiration.SortOrder;
                if (request.SortOrder != current)
                {
                    // Clamp rather than reject: "put this last" is most naturally typed as a number bigger than
                    // the gallery, and failing that request would teach the curator to count rows first.
                    var count = await dbContext.AiStudioInspirations.CountAsync(ct);
                    var target = Math.Clamp(request.SortOrder, 1, count);

                    if (target != current)
                    {
                        await AiStudioInspirationSortOrder.ShiftForMoveAsync(dbContext, current, target, ct);
                        inspiration.SortOrder = target;
                    }
                }

                await dbContext.SaveChangesAsync(ct);
                return Result.Success();
            },
            cancellationToken
        );
    }
}
