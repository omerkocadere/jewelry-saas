using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Application.Common.Interfaces.AiStudio;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;

namespace KuyumSmart.Application.AiStudio.Studio.Inspirations.Promote;

/// <summary>
/// Promotes one finished library variation into the platform-wide inspiration gallery. SuperAdmin-only —
/// the curator is the only safeguard on what other tenants get to see, since the promoted image shows a real
/// jeweler's real piece.
///
/// <para>Copies rather than references: the image is duplicated server-side into the platform's own S3 prefix and
/// the whole recipe is written onto the new row, so the inspiration survives the source asset's deletion and the
/// source tenant's. Nothing downstream ever reads back through <c>SourceAssetId</c>.</para>
///
/// <para>Neither <c>ITenantScoped</c> nor <c>IRequiresModule</c>: this is a platform operation by a caller who
/// has no tenant and no subscription plan to gate on.</para>
///
/// <para><b>One field, because promotion is one click.</b> There is no dialog in front of this any more, so
/// there is nothing to carry a caption or a note — both are edited afterwards on the curation screen, where the
/// curator is looking at the tile they are naming. The recipe's free-text direction rides along untouched and
/// is edited there too; see the update command for why that is safe here and would not have been elsewhere.</para>
///
/// <para>The new row lands at gallery position 1 and pushes the rest down, so the newest curated look leads the
/// gallery's "newest" view without the curator having to place it.</para>
/// </summary>
/// <param name="SourceAssetId">The library variation to promote.</param>
public sealed record PromoteAssetToInspirationCommand(int SourceAssetId) : ICommand<int>;

internal sealed class PromoteAssetToInspirationCommandHandler(
    IApplicationDbContext dbContext,
    IAiStudioAssetService assets,
    IOptions<AiStudioInspirationOptions> inspirationOptions
) : ICommandHandler<PromoteAssetToInspirationCommand, int>
{
    public async Task<Result<int>> Handle(
        PromoteAssetToInspirationCommand request,
        CancellationToken cancellationToken
    )
    {
        // Name the tenant filter rather than dropping all of them. A SuperAdmin's null TenantId already makes it
        // a no-op, so this is a statement of intent — and it keeps the SOFT-DELETE filter ON, which matters: a
        // deleted variation must not be promotable into a gallery everyone sees.
        var source = await dbContext
            .AiStudioAssets.IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .Where(a => a.Id == request.SourceAssetId)
            .Select(a => new
            {
                a.AssetKey,
                a.TenantId,
                a.RecipeJson,
                a.ComposedPrompt,
                a.ModelId,
                a.Seed,
                a.Channel,
                a.Tier,
                a.JewelryType,
                a.Angle,
                a.CreativeDirectionKey,
                // The product photograph this variation was rendered from, read through the owning job exactly as
                // the library's own tile does. Null for a job that carried no source key.
                SourceImageKey = a.Job!.SourceImageKey,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (source is null)
            return Result.Failure<int>(AiStudioErrors.AssetNotFound(request.SourceAssetId));

        // A gallery tile publishes the SOURCE photograph, so only the showcase tenant's own renders may enter.
        // Checked here rather than in a validator for the reason the create command's direction key is: the answer
        // needs a database read, and this handler is already making it. Null config blocks everything by design —
        // see AiStudioInspirationOptions.
        if (source.TenantId != inspirationOptions.Value.ShowcaseTenantId)
            return Result.Failure<int>(AiStudioInspirationErrors.NotShowcaseTenant(request.SourceAssetId));

        var alreadyPromoted = await dbContext.AiStudioInspirations.AnyAsync(
            i => i.SourceAssetId == request.SourceAssetId,
            cancellationToken
        );
        if (alreadyPromoted)
            return Result.Failure<int>(AiStudioInspirationErrors.AlreadyPromoted(request.SourceAssetId));

        var copy = await assets.CopyToInspirationAsync(source.AssetKey, cancellationToken);
        if (copy.IsFailure)
            return Result.Failure<int>(copy.Error);

        // The before-image is a SECOND platform copy, and its failure must not sink the promotion: a tile without a
        // thumbnail is a complete tile, while losing the render over a missing source photo would be the tail
        // wagging the dog. So a failed copy degrades to null — and the render copy above, whose failure DOES abort,
        // is deliberately not treated the same way.
        string? sourceCopyKey = null;
        if (!string.IsNullOrEmpty(source.SourceImageKey))
        {
            var sourceCopy = await assets.CopyToInspirationAsync(source.SourceImageKey, cancellationToken);
            if (sourceCopy.IsSuccess)
                sourceCopyKey = sourceCopy.Value;
        }

        // Every exit below deletes the copied objects first — BOTH of them, render and before-image. They were
        // copied before the row existed (each key is a fresh GUID, not derived from the id), so cleaning up is a
        // plain delete — no insert-stub-then-update dance like the job path needs. Best effort with
        // CancellationToken.None, since the trigger may itself be a cancellation.
        try
        {
            // The S3 copies above stay OUTSIDE this callback deliberately: the execution strategy may replay it
            // on a transient connection fault, and a replayed copy would orphan an object nothing later deletes.
            // Only the two writes belong in here, and they are one unit — the shift without its insert would
            // leave the gallery with nothing at position 1 and every row off by one.
            return await dbContext.ExecuteInTransactionAsync<int>(
                async ct =>
                {
                    await AiStudioInspirationSortOrder.ShiftForInsertAtFrontAsync(dbContext, ct);

                    // Constructed inside the callback for that same replay reason: the helper clears the change
                    // tracker before each attempt, and an instance that already picked up an identity value on a
                    // failed attempt must not be handed back to Add.
                    var inspiration = new AiStudioInspiration
                    {
                        AssetKey = copy.Value,
                        SourceAssetKey = sourceCopyKey,
                        SourceTenantId = source.TenantId,
                        SourceAssetId = request.SourceAssetId,
                        CreativeDirectionKey = source.CreativeDirectionKey,
                        RecipeJson = source.RecipeJson,
                        ComposedPrompt = source.ComposedPrompt,
                        ModelId = source.ModelId,
                        Seed = source.Seed,
                        Channel = source.Channel,
                        Tier = source.Tier,
                        JewelryType = source.JewelryType,
                        Angle = source.Angle,
                        // Both null by design — promotion is one click now, and the curation screen is where a
                        // caption gets written, with the tile in front of the curator.
                        Title = null,
                        Note = null,
                        IsActive = true,
                        UseCount = 0,
                        SortOrder = 1,
                    };

                    dbContext.AiStudioInspirations.Add(inspiration);
                    await dbContext.SaveChangesAsync(ct);
                    return inspiration.Id;
                },
                cancellationToken
            );
        }
        catch (DbUpdateException)
        {
            await DiscardCopiesAsync(copy.Value, sourceCopyKey);

            // WHICH DbUpdateException was it? Ask the database rather than the exception. Sniffing SQL error
            // numbers (2601/2627) would drag the provider into the Application layer, and an exception filter on
            // the request cannot tell the two apart at all — SourceAssetId is a non-nullable int on the command,
            // so any predicate over it is a constant. A row present now means the filtered unique index caught
            // the race it exists to close (two curators, or one double-clicked button) and 409 is the declared
            // answer; anything else is a real write failure and must not be dressed up as "already promoted".
            var lostTheRace = await dbContext.AiStudioInspirations.AnyAsync(
                i => i.SourceAssetId == request.SourceAssetId,
                CancellationToken.None
            );
            if (lostTheRace)
                return Result.Failure<int>(AiStudioInspirationErrors.AlreadyPromoted(request.SourceAssetId));

            throw;
        }
        catch
        {
            await DiscardCopiesAsync(copy.Value, sourceCopyKey);
            throw;
        }
    }

    /// <summary>Removes both platform copies made for a promotion that did not commit. Best effort and
    /// uncancellable: the caller is already on a failure path, and an orphaned S3 object is worse than a slow one.
    /// Takes the keys rather than the entity because the entity is now built inside the transaction callback and
    /// does not exist on this path. The source copy is optional, so its key is only deleted when one was made.</summary>
    private async Task DiscardCopiesAsync(string assetKey, string? sourceAssetKey)
    {
        await assets.DeleteAsync(assetKey, CancellationToken.None);
        if (!string.IsNullOrEmpty(sourceAssetKey))
            await assets.DeleteAsync(sourceAssetKey, CancellationToken.None);
    }

}
