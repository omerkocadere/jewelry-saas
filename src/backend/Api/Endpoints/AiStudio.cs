using KuyumSmart.Application.AiStudio.Studio.Catalog.Common;
using KuyumSmart.Application.AiStudio.Studio.Catalog.Get;
using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Application.AiStudio.Studio.Delete;
using KuyumSmart.Application.AiStudio.Studio.Download;
using KuyumSmart.Application.AiStudio.Studio.Edit;
using KuyumSmart.Application.AiStudio.Studio.Favorite;
using KuyumSmart.Application.AiStudio.Studio.GetActiveJob;
using KuyumSmart.Application.AiStudio.Studio.GetAsset;
using KuyumSmart.Application.AiStudio.Studio.GetJob;
using KuyumSmart.Application.AiStudio.Studio.Library;
using KuyumSmart.Application.AiStudio.Studio.Link;
using KuyumSmart.Application.AiStudio.Studio.Upscale;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// AI Studio render jobs: upload a source image to queue a render (1–4 variations), and poll job
/// status/progress. The actual rendering runs in the background processor; the create call only queues.
/// </summary>
public sealed class AiStudio : IEndpointGroup
{
    public static string? RoutePrefix => "/api/ai-studio";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Most of the group is only tenant-scoped (jobs act on the caller's own tenant). The two operations that
        // reach into a specific store — LinkAssetToProduct and the product-path create (jobs/from-product, which
        // copies an existing product image) — additionally confine a StockOfficer to their own store inside their
        // handlers; that's the only per-store gate the group needs.
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        // The two READ-ONLY routes a SuperAdmin also needs, to browse the platform's renders and pick candidates
        // for the inspiration gallery.
        //
        // A second sub-group, never a widening of the one above, and the difference is data loss rather than
        // style. The global tenant filter is a NO-OP for SuperAdmin (CurrentTenantId is null), and
        // DeleteAsset / SetAssetFavorite / LinkAssetToProduct have zero tenant logic
        // in their handlers — their isolation is that filter, and the shop every caller is known to stand in
        // before it. So the two queries mapped here are the only requests of the group that declare
        // IOpenToSuperAdmin: every other one is refused for a caller with no shop before its handler runs
        // (TenantValidationBehaviour), and the policy above says the same a step earlier, at the door.
        var readAcross = groupBuilder
            .MapGroup(string.Empty)
            .RequireAuthorization(SecurityExtensions.CanManageStoreOrSuperAdminPolicy);

        group
            .MapPost(CreateJob, "jobs")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status402PaymentRequired) // insufficient credit balance
            .ProducesProblem(StatusCodes.Status404NotFound) // scene (or recipe-reuse source asset) not found
            .ProducesProblem(StatusCodes.Status409Conflict) // scene deactivated since the picker loaded
            .ProducesProblem(StatusCodes.Status429TooManyRequests) // per-tenant render-rate cap
            .RequireRateLimiting(RateLimitPolicies.AiGeneration)
            .DisableAntiforgery(); // [FromForm]/IFormFile endpoints require this — see backend.md

        // Product path ("üründen üret"): same render, source is an existing product gallery image copied
        // server-side — a plain JSON call, no multipart re-upload.
        group
            .MapPost(CreateJobFromProduct, "jobs/from-product")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status402PaymentRequired) // insufficient credit balance
            .ProducesProblem(StatusCodes.Status404NotFound) // product image (or recipe-reuse source asset) not found
            .ProducesProblem(StatusCodes.Status409Conflict) // scene deactivated since the picker loaded
            .ProducesProblem(StatusCodes.Status429TooManyRequests) // per-tenant render-rate cap
            .RequireRateLimiting(RateLimitPolicies.AiGeneration);

        // Iterate-edit ("Düzenle"): one finished asset + one instruction → a single edited variation, costing
        // one variation's credits on the asset's own (inherited) channel.
        group
            .MapPost(CreateEditJob, "jobs/edit")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound) // source asset not found
            .ProducesProblem(StatusCodes.Status402PaymentRequired) // insufficient credit balance
            .ProducesProblem(StatusCodes.Status429TooManyRequests) // per-tenant render-rate cap
            .RequireRateLimiting(RateLimitPolicies.AiGeneration);

        // Print/4K ("4K Baskı"): one finished asset → the same image pixel-upscaled to a print-grade master.
        // Flat 1-credit cost; never a regeneration.
        group
            .MapPost(CreateUpscaleJob, "jobs/upscale")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound) // source asset not found
            .ProducesProblem(StatusCodes.Status402PaymentRequired) // insufficient credits
            .ProducesProblem(StatusCodes.Status409Conflict) // already a 4K master
            .ProducesProblem(StatusCodes.Status429TooManyRequests) // per-tenant render-rate cap
            .RequireRateLimiting(RateLimitPolicies.AiGeneration);

        group.MapGet(GetRenderCatalog, "render-catalog").Produces<AiStudioRenderCatalogDto>(StatusCodes.Status200OK);

        group
            .MapGet(GetJob, "jobs/{id:int}")
            .Produces<AiStudioJobDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Recovery read: the create call hands the job id to the browser and nowhere else, so a refresh, a new
        // tab or an app restart loses it and the studio page falls back to a blank create screen while the
        // render is still running and already paid for. This is how the page finds its way back. Declared
        // before "jobs/{id:int}" for readability only — the int constraint keeps the routes from colliding.
        group
            .MapGet(GetActiveJob, "jobs/active")
            .Produces<AiStudioJobDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status204NoContent); // no in-flight job — the normal, quiet case

        // ===== Library (S4): browse / export / delete rendered variations =====
        // On readAcross: a SuperAdmin sees every tenant's library (the filter no-ops for them) and can narrow
        // with ?TenantId=. A tenant caller is unaffected — the filter still pins them to their own rows.
        readAcross
            .MapGet(GetLibrary, "library")
            .Produces<PaginatedList<AiStudioLibraryItemDto>>(StatusCodes.Status200OK);

        // Single-asset summary (signed URL + channel): lets the iterate-edit page survive a hard refresh via
        // ?editFrom=id.
        group
            .MapGet(GetAsset, "assets/{id:int}")
            .Produces<AiStudioAssetDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Also on readAcross so a curator can inspect a candidate at full size before promoting it. Its handler
        // publishes the "Downloaded" like-signal only when the caller owns the asset — see the guard there.
        readAcross
            .MapGet(DownloadAsset, "assets/{id:int}/download")
            // TResponse=Stream emits a binary response schema, so the generated client keeps the bytes
            // instead of parsing them as text. One content type only: declaring a second sends Orval
            // down its Accept-header branch, which never reads the binary schema and hands back a string.
            // Read from AiStudioExport so this declaration cannot drift from what the handler actually streams.
            .Produces<Stream>(StatusCodes.Status200OK, contentType: AiStudioExport.ContentType)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapDelete(DeleteAsset, "assets/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetAssetFavorite, "assets/{id:int}/favorite")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPost(LinkAssetToProduct, "assets/{id:int}/link")
            .Produces<IReadOnlyList<ProductImageDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound) // asset or product not found
            .ProducesProblem(StatusCodes.Status409Conflict); // product image limit reached
    }

    /// <summary>Queue an AI Studio render job from an uploaded source image</summary>
    internal static async Task<IResult> CreateJob(
        IFormFile file,
        [AsParameters] CreateAiStudioJobRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        // IFormFile stays a standalone parameter, not a Command property — a file nested inside a bound
        // record does not survive client generation as multipart (same limitation as CreateProductCommand.Images).
        // Model binding already buffers the upload, so OpenReadStream is seekable without an extra copy.
        using var source = file.OpenReadStream();

        var recipe = AiStudioJobRecipe.From(
            request.CreativeDirectionKey,
            request.SourceRecipeAssetId,
            request.SourceInspirationId
        );
        if (recipe.IsFailure)
            return CustomResults.Problem(recipe);

        var command = new CreateAiStudioJobCommand(
            Source: new AiStudioJobSource.Upload(source),
            Recipe: recipe.Value,
            VariationCount: request.VariationCount,
            Channel: request.Channel,
            UserDirection: request.UserDirection
        );
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(CreatedJob, CustomResults.Problem);
    }

    /// <summary>Queue an AI Studio render job from an existing product image (no re-upload)</summary>
    internal static async Task<IResult> CreateJobFromProduct(
        CreateAiStudioJobFromProductRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        // Kept as its own type rather than binding CreateAiStudioJobCommand directly: Command.Source is a
        // Stream, which has no JSON representation and would leak a bogus empty interface into the wire contract.
        var recipe = AiStudioJobRecipe.From(
            request.CreativeDirectionKey,
            request.SourceRecipeAssetId,
            request.SourceInspirationId
        );
        if (recipe.IsFailure)
            return CustomResults.Problem(recipe);

        var command = new CreateAiStudioJobCommand(
            Source: new AiStudioJobSource.ProductImage(request.ProductImageId),
            Recipe: recipe.Value,
            VariationCount: request.VariationCount,
            Channel: request.Channel,
            UserDirection: request.UserDirection
        );
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(CreatedJob, CustomResults.Problem);
    }

    /// <summary>Queue an iterate-edit job: one instructed change on a finished variation</summary>
    internal static async Task<IResult> CreateEditJob(
        CreateAiStudioEditJobCommand command,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(CreatedJob, CustomResults.Problem);
    }

    /// <summary>Queue a Print/4K upscale job: the same image pixel-upscaled to a print-grade master</summary>
    internal static async Task<IResult> CreateUpscaleJob(
        CreateAiStudioUpscaleJobCommand command,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(CreatedJob, CustomResults.Problem);
    }

    /// <summary>Shared 201 response — Render/product-path/Edit/Upscale all poll the same "jobs/{id}" resource.</summary>
    private static IResult CreatedJob(int id) => Results.Created($"/api/ai-studio/jobs/{id}", id);

    /// <summary>Get one library asset's display summary (signed URL + channel)</summary>
    internal static async Task<IResult> GetAsset(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAiStudioAssetQuery(id), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get an AI Studio render job's status and variation URLs</summary>
    internal static async Task<IResult> GetJob(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAiStudioJobQuery(id), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the caller's in-flight render job so a reloaded page can resume polling</summary>
    internal static async Task<IResult> GetActiveJob(IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetActiveAiStudioJobQuery(), cancellationToken);
        return result.Match(job => job is null ? Results.NoContent() : Results.Ok(job), CustomResults.Problem);
    }

    /// <summary>Get the create-flow catalog: publishing channels plus the allowed variation range</summary>
    internal static async Task<IResult> GetRenderCatalog(IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAiStudioRenderCatalogQuery(), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List the tenant's rendered variation library (paged)</summary>
    internal static async Task<IResult> GetLibrary(
        [AsParameters] GetAiStudioLibraryQuery query,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Download a rendered variation at full resolution as JPEG (0 credits)</summary>
    internal static async Task<IResult> DownloadAsset(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new DownloadAiStudioAssetQuery(id), cancellationToken);
        // No range processing: every byte of this response is synthesised per request (S3 fetch → decode →
        // JPEG re-encode), and each ranged request re-enters this handler, so a resuming client would pay the
        // whole transcode again to collect a few KB. The client fetches it as one blob.
        return result.Match(file => Results.File(file.Content, file.ContentType, file.FileName), CustomResults.Problem);
    }

    /// <summary>Delete a rendered variation from the library</summary>
    internal static async Task<IResult> DeleteAsset(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new DeleteAiStudioAssetCommand(id), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Mark or unmark a rendered variation as a favorite</summary>
    internal static async Task<IResult> SetAssetFavorite(
        int id,
        bool isFavorite,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new SetAiStudioAssetFavoriteCommand(id, isFavorite), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Copy a rendered variation into a product's image gallery (0 credits)</summary>
    internal static async Task<IResult> LinkAssetToProduct(
        int id,
        int productId,
        IMediator mediator,
        CancellationToken cancellationToken,
        // Optional "replace" placement: the new image takes over this gallery slot instead of appending.
        int? replaceProductImageId = null
    )
    {
        var result = await mediator.Send(
            new LinkAiStudioAssetToProductCommand(id, productId, replaceProductImageId),
            cancellationToken
        );
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}

/// <summary>
/// Query-string parameters for <see cref="AiStudio.CreateJob"/>, bound via <c>[AsParameters]</c> (same flattening
/// <see cref="GetAiStudioLibraryQuery"/> uses). Separate from <see cref="CreateAiStudioJobCommand"/> because the
/// file must stay a standalone <c>IFormFile</c> endpoint parameter — see that endpoint's comment.
/// </summary>
public sealed record CreateAiStudioJobRequest(
    int VariationCount,
    AiStudioChannel Channel,
    // Required unless a reproduce source is set; nullable only so those two paths can leave it out.
    string? CreativeDirectionKey = null,
    string? UserDirection = null,
    // Recipe-reuse: reproduces this asset's style; the direction is derived from the source asset when set.
    int? SourceRecipeAssetId = null,
    // Gallery reproduce ("generate one like this"): the platform-curated inspiration whose recipe to apply.
    // Mutually exclusive with SourceRecipeAssetId — the create validator rejects a request carrying both.
    int? SourceInspirationId = null
);

/// <summary>JSON body of the product-path create endpoint — the same creative levers as the upload endpoint.</summary>
/// <remarks>
/// Kept separate from <see cref="CreateAiStudioJobCommand"/>: <c>Command.Source</c> is a <c>Stream</c>, which has
/// no JSON representation, and a non-nullable enum property is always emitted as required in a JSON schema
/// regardless of its C# default — neither works for a JSON body, so the levers here stay nullable and ride
/// straight through to the command (see <see cref="AiStudio.CreateJobFromProduct"/>). Only the summary above
/// reaches the OpenAPI schema; this remark stays in the code.
/// </remarks>
public sealed record CreateAiStudioJobFromProductRequest(
    int ProductImageId,
    int VariationCount,
    AiStudioChannel Channel,
    string? CreativeDirectionKey = null,
    string? UserDirection = null,
    int? SourceRecipeAssetId = null,
    int? SourceInspirationId = null
);
