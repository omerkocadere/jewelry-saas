using KuyumSmart.Application.AiStudio.Studio.Directions.Common;
using KuyumSmart.Application.AiStudio.Studio.Directions.Get;
using KuyumSmart.Application.AiStudio.Studio.Directions.RemoveThumbnail;
using KuyumSmart.Application.AiStudio.Studio.Directions.SetActive;
using KuyumSmart.Application.AiStudio.Studio.Directions.UploadThumbnail;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// AI Studio creative direction catalog: list directions for the picker grid (any authenticated user) and
/// operate them — thumbnail and active flag — as SuperAdmin. A direction is a loose "world" the composer
/// reinterprets on every generation, not a rigid scene recipe (see <c>CreativeDirection</c>).
/// <para>There is no create or update endpoint. The catalog itself — keys, wording, ordering, and the
/// prompt-bearing <c>DirectionSentence</c>/<c>Avoid</c> — is authored in <c>CreativeDirectionSeeder</c> and
/// AppTranslations, so it ships with the code and is covered by <c>CreativeDirectionCatalogTests</c>. An API
/// that could rewrite it would let prod prompts drift away from what the tests assert.</para>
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

        // ===== SuperAdmin only — the two operational knobs the catalog leaves to the admin =====
        var superAdmin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        superAdmin
            .MapPost(SetDirectionActive, "{key}/set-active")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // The thumbnail is the one part of a direction the seeder does not own: it is a real photo an admin
        // picks, not text that belongs in code. Hence an endpoint for it even though the rest is code-owned.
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

    /// <summary>List AI Studio creative directions</summary>
    internal static async Task<IResult> GetDirections(IMediator mediator, bool activeOnly = false)
    {
        var result = await mediator.Send(new GetCreativeDirectionsQuery(activeOnly));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Upload or replace a creative direction's thumbnail</summary>
    internal static async Task<IResult> UploadDirectionThumbnail(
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

    /// <summary>Remove a creative direction's thumbnail</summary>
    internal static async Task<IResult> RemoveDirectionThumbnail(
        string key,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new RemoveCreativeDirectionThumbnailCommand(key), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    public sealed record SetActiveRequest(bool IsActive);

    /// <summary>Activate or deactivate a creative direction</summary>
    internal static async Task<IResult> SetDirectionActive(string key, SetActiveRequest request, IMediator mediator)
    {
        var result = await mediator.Send(new SetCreativeDirectionActiveCommand(key, request.IsActive));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
