using KuyumSmart.Application.AiStudio.Studio.Channels.Common;
using KuyumSmart.Application.AiStudio.Studio.Channels.Get;
using KuyumSmart.Application.AiStudio.Studio.Common;
using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Application.AiStudio.Studio.Delete;
using KuyumSmart.Application.AiStudio.Studio.Download;
using KuyumSmart.Application.AiStudio.Studio.Favorite;
using KuyumSmart.Application.AiStudio.Studio.GetJob;
using KuyumSmart.Application.AiStudio.Studio.Library;
using KuyumSmart.Application.AiStudio.Studio.Link;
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
        // Store-management roles (TenantAdmin + StockOfficer) share the whole group. StockOfficer is
        // additionally confined to its own store inside LinkAssetToProduct — the only operation with a
        // store dimension; jobs/library are tenant-scoped, so the remaining endpoints need no store check.
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        group
            .MapPost(CreateJob, "jobs")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict) // insufficient credit balance
            // [FromForm] endpoints get antiforgery metadata by default in .NET 8+. We rely on
            // SameSite=Lax + CORS for CSRF protection (see COOKIE-AUTH-MIGRATION.md).
            .DisableAntiforgery();

        // Static channel catalog (aspect/tier/credit cost) for the create-flow picker. Read-only, but still scoped to
        // the group's store-management roles (TenantAdmin + StockOfficer) — AI Studio is not exposed to StoreStaff.
        group.MapGet(GetChannels, "channels").Produces<IReadOnlyList<AiStudioChannelDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetJob, "jobs/{id:int}")
            .Produces<AiStudioJobDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ===== Library (S4): browse / export / delete rendered variations =====
        group.MapGet(GetLibrary, "library").Produces<PaginatedList<AiStudioLibraryItemDto>>(StatusCodes.Status200OK);

        group
            .MapGet(DownloadAsset, "assets/{id:int}/download")
            // TResponse=Stream makes .NET 10 emit an OpenAPI `type: string, format: binary` response schema, which
            // NSwag turns into an Observable<FileResponse> (real Blob). A plain .Produces(contentType:) emits no
            // schema, so NSwag generates Observable<void> and discards the bytes. Mirror of the IFormFile→binary
            // handling on the upload side (OpenApiExtensions.MapFormFileToBinary). Schema-only: the handler still
            // returns Results.File over the same Stream.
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

        group
            .MapPost(LinkAssetToProduct, "assets/{id:int}/link")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound) // asset or product not found
            .ProducesProblem(StatusCodes.Status409Conflict); // product image limit reached
    }

    [EndpointSummary("Queue an AI Studio render job from an uploaded source image")]
    private static async Task<IResult> CreateJob(
        IFormFile file,
        int variationCount,
        int presetId,
        AiStudioChannel channel,
        IMediator mediator,
        CancellationToken cancellationToken,
        // Advanced-flow extras: optional, defaulted so the one-click flow can omit them entirely. Bound from the
        // query string. (Defaulted params must follow the non-defaulted service params above.)
        AiStudioShotType shotType = AiStudioShotType.Auto,
        string? userDirection = null,
        SeasonalTheme? seasonalTheme = null,
        // Recipe-reuse: reproduce this library asset's style on the uploaded product. When set, presetId is
        // ignored (the preset is derived from the source asset) — callers may pass 0.
        int? sourceRecipeAssetId = null
    )
    {
        // `file` binds from the multipart body; all scalars (variationCount/presetId/channel + advanced extras)
        // bind from the query string. IFormFile is kept as the lone body parameter (not a [FromForm] record) so
        // NSwag emits a proper FileParameter type rather than a complex form model in the generated OpenAPI schema.
        // Hand the handler IFormFile's own buffered stream directly — do NOT copy it into a MemoryStream.
        // Model binding already buffers the upload (in memory under 64 KB, else spooled to a temp file on
        // disk), so OpenReadStream is seekable, which is all the validation/decode path needs. Copying it
        // into a MemoryStream would force the entire file onto the managed heap (Large Object Heap for any
        // real image), adding GC pressure and a documented DoS risk for no benefit: the handler consumes the
        // stream inline (uploads to S3 before returning) — the background processor only ever gets a job id,
        // never this stream — so there is no request-lifetime decoupling to justify the copy.
        using var source = file.OpenReadStream();

        // Strip any path components from the client-supplied filename to prevent path traversal attacks.
        var safeFileName = Path.GetFileName(file.FileName);
        var command = new CreateAiStudioJobCommand(source, safeFileName, variationCount, presetId, channel)
        {
            ShotType = shotType,
            UserDirection = userDirection,
            SeasonalTheme = seasonalTheme,
            SourceRecipeAssetId = sourceRecipeAssetId,
        };
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(id => Results.Created($"/api/ai-studio/jobs/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Get an AI Studio render job's status and variation URLs")]
    private static async Task<IResult> GetJob(int id, IMediator mediator, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetAiStudioJobQuery(id), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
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
        // Stream the file straight from the (seekable) source stream. Results.File takes ownership and disposes
        // it after writing; enableRangeProcessing lets clients resume/seek since the stream supports it.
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

    [EndpointSummary("Copy a rendered variation into a product's image gallery (0 credits)")]
    private static async Task<IResult> LinkAssetToProduct(
        int id,
        int productId,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new LinkAiStudioAssetToProductCommand(id, productId), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
