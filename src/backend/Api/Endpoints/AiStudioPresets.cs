using System.Globalization;
using KuyumSmart.Application.AiStudio.Studio.Presets.Common;
using KuyumSmart.Application.AiStudio.Studio.Presets.Create;
using KuyumSmart.Application.AiStudio.Studio.Presets.Get;
using KuyumSmart.Application.AiStudio.Studio.Presets.SetActive;
using KuyumSmart.Application.AiStudio.Studio.Presets.Update;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// AI Studio render preset catalog: list presets for the picker (any authenticated user) and manage them
/// (SuperAdmin CRUD). Presets define the render style a job is generated against.
/// </summary>
public sealed class AiStudioPresets : IEndpointGroup
{
    public static string? RoutePrefix => "/api/ai-studio/presets";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== Any authenticated user — the preset picker =====
        groupBuilder
            .MapGet(GetPresets)
            .Produces<IReadOnlyList<AiStudioPresetDto>>(StatusCodes.Status200OK)
            .RequireAuthorization();

        // ===== SuperAdmin only — catalog management =====
        var superAdmin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        superAdmin
            .MapPost(CreatePreset)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        superAdmin
            .MapPut(UpdatePreset, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest) // route id ≠ body id
            .ProducesProblem(StatusCodes.Status404NotFound);

        superAdmin
            .MapPost(SetPresetActive, "{id:int}/set-active")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    [EndpointSummary("List AI Studio render presets")]
    private static async Task<IResult> GetPresets(IMediator mediator, bool activeOnly = false)
    {
        var result = await mediator.Send(new GetAiStudioPresetsQuery(activeOnly, CultureInfo.CurrentUICulture.Name));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create a render preset")]
    private static async Task<IResult> CreatePreset(CreateAiStudioPresetCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(id => Results.Created($"/api/ai-studio/presets/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Update a render preset")]
    private static async Task<IResult> UpdatePreset(int id, UpdateAiStudioPresetCommand command, IMediator mediator)
    {
        if (id != command.Id)
            return Results.BadRequest();

        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    public sealed record SetActiveRequest(bool IsActive);

    [EndpointSummary("Activate or deactivate a render preset")]
    private static async Task<IResult> SetPresetActive(int id, SetActiveRequest request, IMediator mediator)
    {
        var result = await mediator.Send(new SetAiStudioPresetActiveCommand(id, request.IsActive));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
