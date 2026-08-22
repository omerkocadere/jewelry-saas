using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Application.Customers.CreateCustomer;
using KuyumSmart.Application.Customers.Crm.AddCustomerNote;
using KuyumSmart.Application.Customers.Crm.DeleteCustomerNote;
using KuyumSmart.Application.Customers.Crm.GetCustomerNotes;
using KuyumSmart.Application.Customers.Crm.GetUpcomingSpecialDates;
using KuyumSmart.Application.Customers.Crm.SetCustomerTags;
using KuyumSmart.Application.Customers.Crm.SetMarketingConsent;
using KuyumSmart.Application.Customers.Crm.SetMeasurements;
using KuyumSmart.Application.Customers.Crm.SetSpecialDates;
using KuyumSmart.Application.Customers.DeleteCustomer;
using KuyumSmart.Application.Customers.GetCustomer360;
using KuyumSmart.Application.Customers.GetCustomerById;
using KuyumSmart.Application.Customers.GetCustomers;
using KuyumSmart.Application.Customers.SearchCustomers;
using KuyumSmart.Application.Customers.UpdateCustomer;

namespace KuyumSmart.Api.Endpoints;

public sealed class Customers : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // Any tenant role, including StoreStaff. A seller standing at the counter has to be able to
        // find a returning customer, add the one in front of them, and write down what was discussed
        // — a flow the person doing the job cannot complete is a broken flow, whatever the org chart
        // says. Destructive operations are separated out below.
        var group = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        var admin = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        // == Queries =================================================================
        group.MapGet(GetCustomers, string.Empty).Produces<PaginatedList<CustomerListItemDto>>(StatusCodes.Status200OK);

        group.MapGet(SearchCustomers, "search").Produces<List<CustomerOptionDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetUpcomingSpecialDates, "upcoming-dates")
            .Produces<List<UpcomingSpecialDateDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetCustomerById, "{id:int}")
            .Produces<CustomerDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapGet(GetCustomer360, "{id:int}/summary")
            .Produces<Customer360Dto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapGet(GetCustomerNotes, "{customerId:int}/notes")
            .Produces<PaginatedList<CustomerNoteDto>>(StatusCodes.Status200OK);

        // == Commands ================================================================
        group
            .MapPost(CreateCustomer, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPut(UpdateCustomer, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(AddCustomerNote, "{customerId:int}/notes")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapDelete(DeleteCustomerNote, "notes/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetSpecialDates, "{customerId:int}/special-dates")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetMeasurements, "{customerId:int}/measurements")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetCustomerTags, "{customerId:int}/tags")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetMarketingConsent, "{customerId:int}/marketing-consent")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Removing a customer takes their history with them, and the open-balance guard is the only
        // thing standing between a mistake and an erased debt. Admin only.
        admin
            .MapDelete(DeleteCustomer, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    [EndpointSummary("List customers with their open current-account balances")]
    private static async Task<IResult> GetCustomers([AsParameters] GetCustomersQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Type-ahead customer lookup for the counter")]
    private static async Task<IResult> SearchCustomers([AsParameters] SearchCustomersQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Birthdays and anniversaries coming up")]
    private static async Task<IResult> GetUpcomingSpecialDates(
        [AsParameters] GetUpcomingSpecialDatesQuery query,
        ISender sender
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get one customer card")]
    private static async Task<IResult> GetCustomerById(int id, ISender sender)
    {
        var result = await sender.Send(new GetCustomerByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Get the 360 summary for one customer")]
    private static async Task<IResult> GetCustomer360(int id, int? upcomingDays, ISender sender)
    {
        var result = await sender.Send(
            upcomingDays is { } days ? new GetCustomer360Query(id, days) : new GetCustomer360Query(id)
        );
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("List one customer's conversation notes")]
    private static async Task<IResult> GetCustomerNotes([AsParameters] GetCustomerNotesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create a customer and open their current account")]
    private static async Task<IResult> CreateCustomer(CreateCustomerCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/Customers/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Update a customer card")]
    private static async Task<IResult> UpdateCustomer(int id, UpdateCustomerCommand command, ISender sender)
    {
        if (id != command.Id)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Record a conversation with a customer")]
    private static async Task<IResult> AddCustomerNote(int customerId, AddCustomerNoteCommand command, ISender sender)
    {
        if (customerId != command.CustomerId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/Customers/notes/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Delete a conversation note")]
    private static async Task<IResult> DeleteCustomerNote(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteCustomerNoteCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Replace a customer's recurring dates")]
    private static async Task<IResult> SetSpecialDates(int customerId, SetSpecialDatesCommand command, ISender sender)
    {
        if (customerId != command.CustomerId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Replace a customer's measurements")]
    private static async Task<IResult> SetMeasurements(int customerId, SetMeasurementsCommand command, ISender sender)
    {
        if (customerId != command.CustomerId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Set a customer's tags")]
    private static async Task<IResult> SetCustomerTags(int customerId, SetCustomerTagsCommand command, ISender sender)
    {
        if (customerId != command.CustomerId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Record the customer's KVKK marketing-contact answer")]
    private static async Task<IResult> SetMarketingConsent(
        int customerId,
        SetMarketingConsentCommand command,
        ISender sender
    )
    {
        if (customerId != command.CustomerId)
            return Results.BadRequest("Route ID does not match command ID.");

        var result = await sender.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    [EndpointSummary("Delete a customer (soft delete; refused while the account is unsettled)")]
    private static async Task<IResult> DeleteCustomer(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteCustomerCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
