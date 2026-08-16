using KuyumSmart.Application.AiStudio.Studio.Channels.Common;
using KuyumSmart.Application.AiStudio.Studio.Channels.Get;
using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Application.AiStudio.Studio.Delete;
using KuyumSmart.Application.AiStudio.Studio.Download;
using KuyumSmart.Application.AiStudio.Studio.Edit;
using KuyumSmart.Application.AiStudio.Studio.Favorite;
using KuyumSmart.Application.AiStudio.Studio.GetActiveJob;
using KuyumSmart.Application.AiStudio.Studio.GetAsset;
using KuyumSmart.Application.AiStudio.Studio.GetJob;
using KuyumSmart.Application.AiStudio.Studio.ProductChanged;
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
        // DeleteAsset / SetAssetFavorite / LinkAssetToProduct / RecordAssetProductChanged have zero tenant logic
        // in their handlers — 100% of their isolation is that filter. Widening line 35 would hand a SuperAdmin
        // delete rights over every tenant's paid images. The create/edit/upscale handlers would not even reach
        // that far: they open on `currentUser.TenantId!.Value` and would throw, so the caller gets a 500 where a
        // 403 is the correct answer.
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
            .RequireRateLimiting(SecurityExtensions.AiGenerationRateLimitPolicy)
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
            .RequireRateLimiting(SecurityExtensions.AiGenerationRateLimitPolicy);

        // Iterate-edit ("Düzenle"): one finished asset + one instruction → a single edited variation, costing
        // one variation's credits on the asset's own (inherited) channel.
        group
            .MapPost(CreateEditJob, "jobs/edit")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound) // source asset not found
            .ProducesProblem(StatusCodes.Status402PaymentRequired) // insufficient credit balance
            .ProducesProblem(StatusCodes.Status429TooManyRequests) // per-tenant render-rate cap
            .RequireRateLimiting(SecurityExtensions.AiGenerationRateLimitPolicy);

        // Print/4K ("4K Baskı"): one finished asset → the same image pixel-upscaled to a print-grade master.
        // Flat 1-credit cost; never a regeneration.
        group
            .MapPost(CreateUpscaleJob, "jobs/upscale")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound) // source asset not found
            .ProducesProblem(StatusCodes.Status402PaymentRequired) // insufficient credits
            .ProducesProblem(StatusCodes.Status409Conflict) // already a 4K master
            .ProducesProblem(StatusCodes.Status429TooManyRequests) // per-tenant render-rate cap
            .RequireRateLimiting(SecurityExtensions.AiGenerationRateLimitPolicy);

        group.MapGet(GetChannels, "channels").Produces<IReadOnlyList<AiStudioChannelDto>>(StatusCodes.Status200OK);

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
            .Produces<Stream>(StatusCodes.Status200OK, contentType: "image/webp")
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapDelete(DeleteAsset, "assets/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetAssetFavorite, "assets/{id:int}/favorite")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // "The product came out wrong" — an analytics-only signal (spec §10), NOT a free re-render.
        group
            .MapPost(RecordAssetProductChanged, "assets/{id:int}/product-changed")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPost(LinkAssetToProduct, "assets/{id:int}/link")
            .Produces<IReadOnlyList<ProductImageDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound) // asset or product not found
            .ProducesProblem(StatusCodes.Status409Conflict); // product image limit reached
    }

    [EndpointSummary("Queue an AI Studio render job from an uploaded source image")]
    private static async Task<IResult> CreateJob(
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

        var command = new CreateAiStudioJobCommand(
            Source: source,
            VariationCount: request.VariationCount,
            CreativeDirectionKey: request.CreativeDirectionKey,
            Channel: request.Channel,
            UserDirection: request.UserDirection,
            SourceRecipeAssetId: request.SourceRecipeAssetId,
            SourceInspirationId: request.SourceInspirationId
        );
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(CreatedJob, CustomResults.Problem);
    }

    [EndpointSummary("Queue an AI Studio render job from an existing product image (no re-upload)")]
    private static async Task<IResult> CreateJobFromProduct(
        CreateAiStudioJobFromProductRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        // Kept as its own type rather than binding CreateAiStudioJobCommand directly: Command.Source is a
        // Stream, which has no JSON representation and would leak a bogus empty interface into the wire contract.
        var command = new CreateAiStudioJobCommand(
            Source: null,
            VariationCount: request.VariationCount,
            CreativeDirectionKey: request.CreativeDirectionKey,
            Channel: request.Channel,
            UserDirection: request.UserDirection,
            SourceRecipeAssetId: request.SourceRecipeAssetId,
            SourceProductImageId: request.ProductImageId,
            SourceInspirationId: request.SourceInspirationId
        );
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(CreatedJob, CustomResults.Problem);
    }

    [EndpointSummary("Queue an iterate-edit job: one instructed change on a finished variation")]
    private static async Task<IResult> CreateEditJob(
        CreateAiStudioEditJobCommand command,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(CreatedJob, CustomResults.Problem);
    }

    [EndpointSummary("Queue a Print/4K upscale job: the same image pixel-upscaled to a print-grade master")]
    private static async Task<IResult> CreateUpscaleJob(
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

    [EndpointSummary("Get one library asset's display summary (signed URL + channel)")]
    private static async Task<IResult> GetAsset(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAiStudioAssetQuery(id), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get an AI Studio render job's status and variation URLs")]
    private static async Task<IResult> GetJob(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAiStudioJobQuery(id), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get the caller's in-flight render job so a reloaded page can resume polling")]
    private static async Task<IResult> GetActiveJob(IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetActiveAiStudioJobQuery(), cancellationToken);
        return result.Match(job => job is null ? Results.NoContent() : Results.Ok(job), CustomResults.Problem);
    }

    [EndpointSummary("List the publishing channels (aspect, tier, credit cost) for the create flow")]
    private static async Task<IResult> GetChannels(IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAiStudioChannelsQuery(), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("List the tenant's rendered variation library (paged)")]
    private static async Task<IResult> GetLibrary(
        [AsParameters] GetAiStudioLibraryQuery query,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Download a rendered variation, optionally resized (0 credits)")]
    private static async Task<IResult> DownloadAsset(
        int id,
        AiStudioExportFormat format,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new DownloadAiStudioAssetQuery(id, format), cancellationToken);
        return result.Match(
            file => Results.File(file.Content, file.ContentType, file.FileName, enableRangeProcessing: true),
            CustomResults.Problem
        );
    }

    [EndpointSummary("Delete a rendered variation from the library")]
    private static async Task<IResult> DeleteAsset(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new DeleteAiStudioAssetCommand(id), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Mark or unmark a rendered variation as a favorite")]
    private static async Task<IResult> SetAssetFavorite(
        int id,
        bool isFavorite,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new SetAiStudioAssetFavoriteCommand(id, isFavorite), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Record that a rendered variation broke the product (analytics signal, not a re-render)")]
    private static async Task<IResult> RecordAssetProductChanged(
        int id,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new RecordAiStudioAssetProductChangedCommand(id), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Copy a rendered variation into a product's image gallery (0 credits)")]
    private static async Task<IResult> LinkAssetToProduct(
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
    // Blank/null resolves to the hidden "auto" creative direction in the handler.
    string? CreativeDirectionKey = null,
    string? UserDirection = null,
    // Recipe-reuse: reproduces this asset's style; the direction is derived from the source asset when set.
    int? SourceRecipeAssetId = null,
    // Gallery reproduce ("generate one like this"): the platform-curated inspiration whose recipe to apply.
    // Mutually exclusive with SourceRecipeAssetId — the create validator rejects a request carrying both.
    int? SourceInspirationId = null
);

/// <summary>
/// JSON body of the product-path create endpoint ("üründen üret") — same creative levers as the upload endpoint.
/// Kept separate from <see cref="CreateAiStudioJobCommand"/>: <c>Command.Source</c> is a <c>Stream</c>, which has
/// no JSON representation, and a non-nullable enum property is always emitted as required in a JSON schema
/// regardless of its C# default — neither works for a JSON body, so the levers here stay nullable and ride
/// straight through to the command (see <see cref="AiStudio.CreateJobFromProduct"/>).
/// </summary>
public sealed record CreateAiStudioJobFromProductRequest(
    int ProductImageId,
    int VariationCount,
    AiStudioChannel Channel,
    string? CreativeDirectionKey = null,
    string? UserDirection = null,
    int? SourceRecipeAssetId = null,
    int? SourceInspirationId = null
);
