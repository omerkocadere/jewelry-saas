using KuyumSmart.Application.AiStudio.Studio.Rendering;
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
/// </summary>
/// <param name="SourceAssetId">The library variation to promote.</param>
/// <param name="Title">Optional caption for this image. Blank is a normal answer, not a missing one.</param>
/// <param name="Note">Optional internal note; never shown to tenants.</param>
/// <param name="UserDirection">The curator's free-text direction, stored on the inspiration's OWN recipe. It
/// REPLACES the source jeweler's words rather than adding to them, and omitting it (the default) strips them —
/// see the handler for why carrying them over would be a disclosure.</param>
public sealed record PromoteAssetToInspirationCommand(
    int SourceAssetId,
    string? Title = null,
    string? Note = null,
    string? UserDirection = null
) : ICommand<int>;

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

        var inspiration = new AiStudioInspiration
        {
            AssetKey = copy.Value,
            SourceAssetKey = sourceCopyKey,
            SourceTenantId = source.TenantId,
            SourceAssetId = request.SourceAssetId,
            CreativeDirectionKey = source.CreativeDirectionKey,
            RecipeJson = RewriteUserDirection(source.RecipeJson, request.UserDirection),
            ComposedPrompt = source.ComposedPrompt,
            ModelId = source.ModelId,
            Seed = source.Seed,
            Channel = source.Channel,
            Tier = source.Tier,
            JewelryType = source.JewelryType,
            Angle = source.Angle,
            Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            IsActive = true,
            UseCount = 0,
        };

        // Every exit below deletes the copied objects first — BOTH of them, render and before-image. They were
        // copied before the row existed (each key is a fresh GUID, not derived from the id), so cleaning up is a
        // plain delete — no insert-stub-then-update dance like the job path needs. Best effort with
        // CancellationToken.None, since the trigger may itself be a cancellation.
        try
        {
            dbContext.AiStudioInspirations.Add(inspiration);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await DiscardCopiesAsync(inspiration);

            // WHICH DbUpdateException was it? Ask the database rather than the exception. Sniffing SQL error
            // numbers (2601/2627) would drag the provider into the Application layer, and an exception filter on
            // the request cannot tell the two apart at all — SourceAssetId is a non-nullable int on the command,
            // so any predicate over it is a constant. A row present now means the filtered unique index caught
            // the race it exists to close (two curators, or one double-submitted dialog) and 409 is the declared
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
            await DiscardCopiesAsync(inspiration);
            throw;
        }

        return inspiration.Id;
    }

    /// <summary>Removes both platform copies made for a promotion that did not commit. Best effort and
    /// uncancellable: the caller is already on a failure path, and an orphaned S3 object is worse than a slow one.
    /// The source copy is optional, so its key is only deleted when one was actually made.</summary>
    private async Task DiscardCopiesAsync(AiStudioInspiration inspiration)
    {
        await assets.DeleteAsync(inspiration.AssetKey, CancellationToken.None);
        if (!string.IsNullOrEmpty(inspiration.SourceAssetKey))
            await assets.DeleteAsync(inspiration.SourceAssetKey, CancellationToken.None);
    }

    /// <summary>
    /// Replaces the recipe's user direction with the curator's reviewed value.
    ///
    /// <para>This is the whole reason promotion takes a <c>UserDirection</c> at all. <c>RenderRecipe.UserDirection</c>
    /// is the source jeweler's free text, and reproduce deliberately carries it forward (it is a quality feature —
    /// the look is not the look without it). A jeweler may well have typed a brand, a store name or a campaign
    /// line there. Copied verbatim into a platform-wide inspiration, that text would be re-applied to every other
    /// tenant's prompts — an indirect disclosure no DTO audit can catch, because it never appears in a response.</para>
    ///
    /// <para>An unparseable recipe is passed through untouched rather than dropped: the runner degrades gracefully
    /// on a null recipe, and there is no user direction in unreadable JSON to leak.</para>
    /// </summary>
    private static string RewriteUserDirection(string recipeJson, string? reviewedDirection)
    {
        var recipe = RenderRecipe.FromJson(recipeJson);
        if (recipe is null)
            return recipeJson;

        var cleaned = string.IsNullOrWhiteSpace(reviewedDirection) ? null : reviewedDirection.Trim();
        return (recipe with { UserDirection = cleaned }).ToJson();
    }
}
