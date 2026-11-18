using KuyumSmart.Application.CounterpartyTags.Common;
using KuyumSmart.Application.CounterpartyTags.CreateCounterpartyTag;
using KuyumSmart.Application.CounterpartyTags.DeleteCounterpartyTag;
using KuyumSmart.Application.CounterpartyTags.GetCounterpartyTags;
using KuyumSmart.Application.CounterpartyTags.UpdateCounterpartyTag;

namespace KuyumSmart.Api.Endpoints;

public sealed class CounterpartyTags : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Everyone reads them — they are drawn on every customer row and every filter panel.
        var reads = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        // Defining the tenant's own vocabulary is not a counter decision: a tag renamed mid-shift
        // changes what every existing chip means.
        var writes = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        reads.MapGet(GetCounterpartyTags, string.Empty).Produces<List<CounterpartyTagDto>>(StatusCodes.Status200OK);

        writes
            .MapPost(CreateCounterpartyTag, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        writes
            .MapPut(UpdateCounterpartyTag, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        writes
            .MapDelete(DeleteCounterpartyTag, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>List the tenant's customer tags</summary>
    internal static async Task<IResult> GetCounterpartyTags(ISender sender)
    {
        var result = await sender.Send(new GetCounterpartyTagsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Create a customer tag</summary>
    internal static async Task<IResult> CreateCounterpartyTag(CreateCounterpartyTagCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/CounterpartyTags/{id}", id), CustomResults.Problem);
    }

    /// <summary>Rename or recolour a customer tag</summary>
    internal static async Task<IResult> UpdateCounterpartyTag(
        int id,
        UpdateCounterpartyTagCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete a customer tag (refused while customers still carry it)</summary>
    internal static async Task<IResult> DeleteCounterpartyTag(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteCounterpartyTagCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
