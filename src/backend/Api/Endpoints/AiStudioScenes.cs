using System.Globalization;
using KuyumSmart.Application.AiStudio.Studio.Scenes.Common;
using KuyumSmart.Application.AiStudio.Studio.Scenes.Create;
using KuyumSmart.Application.AiStudio.Studio.Scenes.Get;
using KuyumSmart.Application.AiStudio.Studio.Scenes.RemoveThumbnail;
using KuyumSmart.Application.AiStudio.Studio.Scenes.SetActive;
using KuyumSmart.Application.AiStudio.Studio.Scenes.Update;
using KuyumSmart.Application.AiStudio.Studio.Scenes.UploadThumbnail;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// AI Studio scene tile catalog: list tiles for the picker grid (render-capable roles + SuperAdmin) and manage
/// them (SuperAdmin CRUD). A tile defines the scene family a job renders against; the light mood is a separate
/// axis picked per job from the tile's compatible modes.
/// </summary>
public sealed class AiStudioScenes : IEndpointGroup
{
    public static string? RoutePrefix => "/api/ai-studio/scenes";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== Render-capable roles (TenantAdmin + StockOfficer) or SuperAdmin — the scene picker grid =====
        // Matches who can actually create a job (the main /api/ai-studio group runs under CanManageStore) plus
        // SuperAdmin for the catalog screen; read-only StoreStaff, who can never render, has no reason to list it.
        groupBuilder
            .MapGet(GetScenes)
            .Produces<IReadOnlyList<SceneFamilyDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.CanManageStoreOrSuperAdminPolicy);

        // ===== SuperAdmin only — catalog management =====
        var superAdmin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        superAdmin
            .MapPost(CreateScene)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        superAdmin
            .MapPut(UpdateScene, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        superAdmin
            .MapPost(SetSceneActive, "{id:int}/set-active")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Its own endpoint rather than folded into Update: the thumbnail is a binary upload (multipart), while
        // Update is a plain JSON body — bundling them would force every metadata-only save (rename, reorder,
        // re-pool props) to re-send the image bytes too. Split keeps each save minimal.
        superAdmin
            .MapPost(UploadSceneThumbnail, "{id:int}/thumbnail")
            .Produces<string>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // IFormFile endpoints get antiforgery metadata by default in .NET 8+. We rely on
            // SameSite=Lax + CORS for CSRF protection (see COOKIE-AUTH-MIGRATION.md).
            .DisableAntiforgery();

        superAdmin
            .MapDelete(RemoveSceneThumbnail, "{id:int}/thumbnail")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    [EndpointSummary("List AI Studio scene tiles")]
    private static async Task<IResult> GetScenes(IMediator mediator, bool activeOnly = false)
    {
        var result = await mediator.Send(new GetSceneFamiliesQuery(activeOnly, CultureInfo.CurrentUICulture.Name));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create a scene tile")]
    private static async Task<IResult> CreateScene(CreateSceneFamilyCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(id => Results.Created($"/api/ai-studio/scenes/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Update a scene tile")]
    private static async Task<IResult> UpdateScene(int id, UpdateSceneFamilyCommand command, IMediator mediator)
    {
        if (id != command.Id)
            return Results.BadRequest();

        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Upload or replace a scene tile's thumbnail")]
    private static async Task<IResult> UploadSceneThumbnail(
        int id,
        IFormFile file,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        // IFormFile is the lone body parameter (multipart) so NSwag emits a proper FileParameter. Model
        // binding buffers the upload, so OpenReadStream is seekable — hand it to the handler directly
        // (see AiStudio.CreateJob for the full no-MemoryStream-copy rationale).
        using var content = file.OpenReadStream();
        var result = await mediator.Send(new UploadSceneFamilyThumbnailCommand(id, content), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Remove a scene tile's thumbnail")]
    private static async Task<IResult> RemoveSceneThumbnail(
        int id,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new RemoveSceneFamilyThumbnailCommand(id), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    public sealed record SetActiveRequest(bool IsActive);

    [EndpointSummary("Activate or deactivate a scene tile")]
    private static async Task<IResult> SetSceneActive(int id, SetActiveRequest request, IMediator mediator)
    {
        var result = await mediator.Send(new SetSceneFamilyActiveCommand(id, request.IsActive));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
