using KuyumSmart.Application.AiStudio.Studio.Inspirations.Common;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Delete;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Favorite;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Get;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.GetCuration;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Promote;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.SetActive;
using KuyumSmart.Application.AiStudio.Studio.Inspirations.Update;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// The curated inspiration gallery: a platform-wide showcase of exemplar renders that any tenant can browse and
/// reproduce onto their own product ("generate one like this", which rides the existing recipe-reuse path).
///
/// <para>Its own group rather than more routes on <see cref="AiStudio"/>: that group's whole premise is one
/// tenant-role policy, and these routes need two different ones. The split also keeps the two tenant-facing reads
/// (which must never disclose a source) physically apart from the curation reads (which must).</para>
/// </summary>
public sealed class AiStudioInspirations : IEndpointGroup
{
    public static string? RoutePrefix => "/api/ai-studio/inspirations";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== Tenant-facing: browse the gallery and star what you like =====
        // Same policy as the studio itself — the gallery only makes sense to someone who can go on to render
        // from it. Every response here is AiStudioInspirationDto, which carries no source field at all.
        var tenant = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        tenant
            .MapGet(GetInspirations)
            .Produces<PaginatedList<AiStudioInspirationDto>>(StatusCodes.Status200OK);

        tenant
            .MapPut(SetInspirationFavorite, "{id:int}/favorite")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // ===== SuperAdmin only: curation =====
        // The curator is the sole safeguard on what tenants get to see here, since a promoted image shows a real
        // jeweler's real piece. These are also the only routes allowed to name a source tenant.
        var superAdmin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        superAdmin
            .MapPost(PromoteAsset)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound) // source asset not found (or soft-deleted)
            .ProducesProblem(StatusCodes.Status409Conflict); // already promoted

        superAdmin
            .MapGet(GetInspirationsForCuration, "curation")
            .Produces<PaginatedList<AiStudioInspirationAdminDto>>(StatusCodes.Status200OK);

        superAdmin
            .MapPut(UpdateInspiration, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        superAdmin
            .MapPost(SetInspirationActive, "{id:int}/set-active")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        superAdmin
            .MapDelete(DeleteInspiration, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    /// <summary>Browse the curated inspiration gallery (paged; all, newest or favorites)</summary>
    internal static async Task<IResult> GetInspirations(
        [AsParameters] GetAiStudioInspirationsQuery query,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Star or unstar a gallery inspiration for the current tenant</summary>
    internal static async Task<IResult> SetInspirationFavorite(
        int id,
        SetFavoriteRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(
            new SetAiStudioInspirationFavoriteCommand(id, request.IsFavorite),
            cancellationToken
        );
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Promote a library variation into the inspiration gallery</summary>
    internal static async Task<IResult> PromoteAsset(
        PromoteAssetToInspirationCommand command,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(command, cancellationToken);
        return result.Match(
            id => Results.Created($"/api/ai-studio/inspirations/{id}", id),
            CustomResults.Problem
        );
    }

    /// <summary>List every inspiration for curation, including de-listed ones</summary>
    internal static async Task<IResult> GetInspirationsForCuration(
        [AsParameters] GetAiStudioInspirationsForCurationQuery query,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(query, cancellationToken);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Edit a curated inspiration's title, note and ordering</summary>
    internal static async Task<IResult> UpdateInspiration(
        int id,
        UpdateAiStudioInspirationCommand command,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        if (id != command.Id)
            return Results.BadRequest();

        var result = await mediator.Send(command, cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>List or de-list a curated inspiration</summary>
    internal static async Task<IResult> SetInspirationActive(
        int id,
        SetActiveRequest request,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(
            new SetAiStudioInspirationActiveCommand(id, request.IsActive),
            cancellationToken
        );
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Remove a curated inspiration from the gallery</summary>
    internal static async Task<IResult> DeleteInspiration(
        int id,
        IMediator mediator,
        CancellationToken cancellationToken
    )
    {
        var result = await mediator.Send(new DeleteAiStudioInspirationCommand(id), cancellationToken);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    public sealed record SetFavoriteRequest(bool IsFavorite);

    public sealed record SetActiveRequest(bool IsActive);
}
