using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.Counterparties.CreateCounterparty;
using KuyumSmart.Application.Counterparties.Crm.AddCounterpartyNote;
using KuyumSmart.Application.Counterparties.Crm.DeleteCounterpartyNote;
using KuyumSmart.Application.Counterparties.Crm.GetCounterpartyNotes;
using KuyumSmart.Application.Counterparties.Crm.GetUpcomingSpecialDates;
using KuyumSmart.Application.Counterparties.Crm.SetCounterpartyTags;
using KuyumSmart.Application.Counterparties.Crm.SetMarketingConsent;
using KuyumSmart.Application.Counterparties.Crm.SetMeasurements;
using KuyumSmart.Application.Counterparties.Crm.SetSpecialDates;
using KuyumSmart.Application.Counterparties.DeleteCounterparty;
using KuyumSmart.Application.Counterparties.GetCounterparty360;
using KuyumSmart.Application.Counterparties.GetCounterpartyById;
using KuyumSmart.Application.Counterparties.GetCounterparties;
using KuyumSmart.Application.Counterparties.SearchCounterparties;
using KuyumSmart.Application.Counterparties.UpdateCounterparty;

namespace KuyumSmart.Api.Endpoints;

public sealed class Counterparties : IEndpointGroup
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
        group.MapGet(GetCounterparties, string.Empty).Produces<PaginatedList<CounterpartyListItemDto>>(StatusCodes.Status200OK);

        group.MapGet(SearchCounterparties, "search").Produces<List<CounterpartyOptionDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetUpcomingSpecialDates, "upcoming-dates")
            .Produces<List<UpcomingSpecialDateDto>>(StatusCodes.Status200OK);

        group
            .MapGet(GetCounterpartyById, "{id:int}")
            .Produces<CounterpartyDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapGet(GetCounterparty360, "{id:int}/summary")
            .Produces<Counterparty360Dto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapGet(GetCounterpartyNotes, "{counterpartyId:int}/notes")
            .Produces<PaginatedList<CounterpartyNoteDto>>(StatusCodes.Status200OK);

        // == Commands ================================================================
        group
            .MapPost(CreateCounterparty, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPut(UpdateCounterparty, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group
            .MapPost(AddCounterpartyNote, "{counterpartyId:int}/notes")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapDelete(DeleteCounterpartyNote, "notes/{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetSpecialDates, "{counterpartyId:int}/special-dates")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetMeasurements, "{counterpartyId:int}/measurements")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetCounterpartyTags, "{counterpartyId:int}/tags")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group
            .MapPut(SetMarketingConsent, "{counterpartyId:int}/marketing-consent")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Removing a customer takes their history with them, and the open-balance guard is the only
        // thing standing between a mistake and an erased debt. Admin only.
        admin
            .MapDelete(DeleteCounterparty, "{id:int}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>List customers with their open current-account balances</summary>
    internal static async Task<IResult> GetCounterparties([AsParameters] GetCounterpartiesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Type-ahead customer lookup for the counter</summary>
    internal static async Task<IResult> SearchCounterparties([AsParameters] SearchCounterpartiesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Birthdays and anniversaries coming up</summary>
    internal static async Task<IResult> GetUpcomingSpecialDates(
        [AsParameters] GetUpcomingSpecialDatesQuery query,
        ISender sender
    )
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get one customer card</summary>
    internal static async Task<IResult> GetCounterpartyById(int id, ISender sender)
    {
        var result = await sender.Send(new GetCounterpartyByIdQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get the 360 summary for one customer</summary>
    internal static async Task<IResult> GetCounterparty360(int id, int? upcomingDays, ISender sender)
    {
        var result = await sender.Send(
            upcomingDays is { } days ? new GetCounterparty360Query(id, days) : new GetCounterparty360Query(id)
        );
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>List one customer's conversation notes</summary>
    internal static async Task<IResult> GetCounterpartyNotes([AsParameters] GetCounterpartyNotesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Create a customer and open their current account</summary>
    internal static async Task<IResult> CreateCounterparty(CreateCounterpartyCommand command, ISender sender)
    {
        var result = await sender.Send(command);
        return result.Match(id => Results.Created($"/api/Counterparties/{id}", id), CustomResults.Problem);
    }

    /// <summary>Update a customer card</summary>
    internal static async Task<IResult> UpdateCounterparty(int id, UpdateCounterpartyCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Record a conversation with a customer</summary>
    internal static async Task<IResult> AddCounterpartyNote(int counterpartyId, AddCounterpartyNoteCommand command, ISender sender)
    {
        var result = await sender.Send(command with { CounterpartyId = counterpartyId });
        return result.Match(id => Results.Created($"/api/Counterparties/notes/{id}", id), CustomResults.Problem);
    }

    /// <summary>Delete a conversation note</summary>
    internal static async Task<IResult> DeleteCounterpartyNote(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteCounterpartyNoteCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Replace a customer's recurring dates</summary>
    internal static async Task<IResult> SetSpecialDates(int counterpartyId, SetSpecialDatesCommand command, ISender sender)
    {
        var result = await sender.Send(command with { CounterpartyId = counterpartyId });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Replace a customer's measurements</summary>
    internal static async Task<IResult> SetMeasurements(int counterpartyId, SetMeasurementsCommand command, ISender sender)
    {
        var result = await sender.Send(command with { CounterpartyId = counterpartyId });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Set a customer's tags</summary>
    internal static async Task<IResult> SetCounterpartyTags(int counterpartyId, SetCounterpartyTagsCommand command, ISender sender)
    {
        var result = await sender.Send(command with { CounterpartyId = counterpartyId });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Record the customer's KVKK marketing-contact answer</summary>
    internal static async Task<IResult> SetMarketingConsent(
        int counterpartyId,
        SetMarketingConsentCommand command,
        ISender sender
    )
    {
        var result = await sender.Send(command with { CounterpartyId = counterpartyId });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Delete a customer (soft delete; refused while the account is unsettled)</summary>
    internal static async Task<IResult> DeleteCounterparty(int id, ISender sender)
    {
        var result = await sender.Send(new DeleteCounterpartyCommand(id));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
