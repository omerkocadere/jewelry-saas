using KuyumSmart.Application.AiStudio.Studio.Directions.Common;
using KuyumSmart.Application.AiStudio.Studio.Directions.Create;
using KuyumSmart.Application.AiStudio.Studio.Directions.Get;
using KuyumSmart.Application.AiStudio.Studio.Directions.RemoveThumbnail;
using KuyumSmart.Application.AiStudio.Studio.Directions.SetActive;
using KuyumSmart.Application.AiStudio.Studio.Directions.Update;
using KuyumSmart.Application.AiStudio.Studio.Directions.UploadThumbnail;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// AI Studio creative direction catalog: list directions for the picker grid (any authenticated user) and
/// manage them (SuperAdmin CRUD). A direction is a loose "world" the composer reinterprets on every
/// generation — not a rigid scene recipe (see <c>CreativeDirection</c>).
/// </summary>
public sealed class AiStudioDirections : IEndpointGroup
{
    public static string? RoutePrefix => "/api/ai-studio/directions";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== Any authenticated user — the direction picker grid =====
        groupBuilder
            .MapGet(GetDirections)
            .Produces<IReadOnlyList<DirectionDto>>(StatusCodes.Status200OK)
            .RequireAuthorization();

        // ===== SuperAdmin only — catalog management =====
        var superAdmin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        superAdmin
            .MapPost(CreateDirection)
            .Produces<string>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        superAdmin
            .MapPut(UpdateDirection, "{key}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        superAdmin
            .MapPost(SetDirectionActive, "{key}/set-active")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Its own endpoint rather than folded into Update: the thumbnail is a binary upload (multipart), while
        // Update is a plain JSON body — bundling them would force every metadata-only save (rename, reorder,
        // re-word the direction sentence) to re-send the image bytes too. Split keeps each save minimal.
        superAdmin
            .MapPost(UploadDirectionThumbnail, "{key}/thumbnail")
            .Produces<string>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            // IFormFile endpoints get antiforgery metadata by default in .NET 8+. We rely on
            // SameSite=Lax + CORS for CSRF protection (see COOKIE-AUTH-MIGRATION.md).
            .DisableAntiforgery();

        superAdmin
            .MapDelete(RemoveDirectionThumbnail, "{key}/thumbnail")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    [EndpointSummary("List AI Studio creative directions")]
    private static async Task<IResult> GetDirections(IMediator mediator, bool activeOnly = false)
    {
        var result = await mediator.Send(new GetCreativeDirectionsQuery(activeOnly));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create a creative direction")]
    private static async Task<IResult> CreateDirection(CreateCreativeDirectionCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(key => Results.Created($"/api/ai-studio/directions/{key}", key), CustomResults.Problem);
    }

    [EndpointSummary("Update a creative direction")]
    private static async Task<IResult> UpdateDirection(
        string key,
        UpdateCreativeDirectionCommand command,
        IMediator mediator
    )
    {
        if (!string.Equals(key, command.Key, StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest();

        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Upload or replace a creative direction's thumbnail")]
    private static async Task<IResult> UploadDirectionThumbnail(
        string key,
        IFormFile file,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        // IFormFile is the lone body parameter (multipart) so the generated client emits a real file field. Model
        // binding buffers the upload, so OpenReadStream is seekable — hand it to the handler directly
        // (see AiStudio.CreateJob for the full no-MemoryStream-copy rationale).
        using var content = file.OpenReadStream();
        var result = await mediator.Send(new UploadCreativeDirectionThumbnailCommand(key, content), cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Remove a creative direction's thumbnail")]
    private static async Task<IResult> RemoveDirectionThumbnail(
        string key,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new RemoveCreativeDirectionThumbnailCommand(key), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    public sealed record SetActiveRequest(bool IsActive);

    [EndpointSummary("Activate or deactivate a creative direction")]
    private static async Task<IResult> SetDirectionActive(string key, SetActiveRequest request, IMediator mediator)
    {
        var result = await mediator.Send(new SetCreativeDirectionActiveCommand(key, request.IsActive));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
