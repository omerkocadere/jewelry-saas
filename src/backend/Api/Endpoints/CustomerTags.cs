using KuyumSmart.Application.CustomerTags.Common;
using KuyumSmart.Application.CustomerTags.CreateCustomerTag;
using KuyumSmart.Application.CustomerTags.DeleteCustomerTag;
using KuyumSmart.Application.CustomerTags.GetCustomerTags;
using KuyumSmart.Application.CustomerTags.UpdateCustomerTag;

namespace KuyumSmart.Api.Endpoints;

public sealed class CustomerTags : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Everyone reads them — they are drawn on every customer row and every filter panel.
        var reads = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        // Defining the shop's own vocabulary is not a counter decision: a tag renamed mid-shift
        // changes what every existing chip means.
        var writes = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.CanManageStorePolicy);

        reads.MapGet(GetCustomerTags, string.Empty).Produces<List<CustomerTagDto>>(StatusCodes.Status200OK);

        writes
            .MapPost(CreateCustomerTag, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        writes
            .MapPut(UpdateCustomerTag, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        writes
            .MapDelete(DeleteCustomerTag, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>List the tenant's customer tags</summary>
    internal static async Task<IResult> GetCustomerTags(ISender sender)
    {
        var result = await sender.Send(new GetCustomerTagsQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Create a customer tag</summary>
    internal static async Task<IResult> CreateCustomerTag(CreateCustomerTagCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/CustomerTags/{id}", id), CustomResults.Problem);
    }

    /// <summary>Rename or recolour a customer tag</summary>
    internal static async Task<IResult> UpdateCustomerTag(int id, UpdateCustomerTagCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete a customer tag (refused while customers still carry it)</summary>
    internal static async Task<IResult> DeleteCustomerTag(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteCustomerTagCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
