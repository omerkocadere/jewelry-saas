using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.SubscriptionPlans.Common;
using KuyumSmart.Application.SubscriptionPlans.Create;
using KuyumSmart.Application.SubscriptionPlans.GetAll;
using KuyumSmart.Application.SubscriptionPlans.SetActive;
using KuyumSmart.Application.SubscriptionPlans.Update;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// SuperAdmin-managed catalog of subscription plans.
/// Plans drive seat pricing, default product cap, and enabled feature modules.
/// </summary>
public sealed class SubscriptionPlans : EndpointGroupBase
{
    public override string? GroupName => "SubscriptionPlans";

    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetAll, string.Empty)
            .Produces<IReadOnlyList<SubscriptionPlanDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(Create, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPut(Update, "{id}")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(SetActive, "{id}/set-active")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);
    }

    [EndpointSummary("List all subscription plans")]
    private static async Task<IResult> GetAll(IMediator mediator, bool activeOnly = false)
    {
        var result = await mediator.Send(new GetAllSubscriptionPlansQuery(activeOnly));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    [EndpointSummary("Create a new subscription plan")]
    private static async Task<IResult> Create(CreateSubscriptionPlanCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(id => Results.Created($"/api/SubscriptionPlans/{id}", id), CustomResults.Problem);
    }

    [EndpointSummary("Update an existing subscription plan")]
    private static async Task<IResult> Update(int id, UpdateSubscriptionPlanCommand command, IMediator mediator)
    {
        if (id != command.Id)
            return Results.BadRequest();

        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    public sealed record SetActiveRequest(bool IsActive);

    [EndpointSummary("Activate or deactivate a subscription plan")]
    private static async Task<IResult> SetActive(int id, SetActiveRequest request, IMediator mediator)
    {
        var result = await mediator.Send(new SetSubscriptionPlanActiveCommand(id, request.IsActive));
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
