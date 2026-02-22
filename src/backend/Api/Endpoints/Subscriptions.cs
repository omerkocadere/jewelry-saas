using KuyumSmart.Api.Extensions;
using KuyumSmart.Application.Subscriptions.Cancel;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Subscriptions.Create;
using KuyumSmart.Application.Subscriptions.GetByTenant;
using KuyumSmart.Application.Subscriptions.GetUsage;
using KuyumSmart.Application.Subscriptions.RecordPayment;
using KuyumSmart.Application.Subscriptions.Update;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Subscription management endpoints.
/// Split into two groups: Admin (tenant-scoped) and Platform (SuperAdmin-only).
/// </summary>
public sealed class Subscriptions : EndpointGroupBase
{
    // GroupName drives the OpenAPI tag → generates SubscriptionsClient
    public override string? GroupName => "Subscriptions";

    public override void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== ADMIN ENDPOINTS (Tenant-scoped) =====
        groupBuilder
            .MapGet(GetSubscriptionByTenant, "tenant/{tenantId}")
            .WithSummary("Get subscription details for tenant (SuperAdmin: any tenant, Admin: own tenant)")
            .Produces<SubscriptionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetUsage, "usage/{tenantId}")
            .WithSummary(
                "Get current usage and plan limits (SuperAdmin: specify tenantId, TenantAdmin: uses own tenant)"
            )
            .Produces<UsageInfoDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        // ===== PLATFORM ENDPOINTS (SuperAdmin-only) =====
        groupBuilder
            .MapPost(CreateSubscription, string.Empty)
            .WithSummary("Create new subscription with first period (SuperAdmin only)")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(RecordPayment, "record-payment")
            .WithSummary("Record manual payment (SuperAdmin only)")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(UpdateSubscription, "update")
            .WithSummary("Update subscription plan and/or billing cycle (SuperAdmin only)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(CancelSubscription, "cancel")
            .WithSummary("Cancel subscription auto-renewal (stops auto-renewal after current period)")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);
    }

    // ===== ADMIN ENDPOINT HANDLERS =====

    private static async Task<IResult> GetSubscriptionByTenant(int tenantId, IMediator mediator)
    {
        var result = await mediator.Send(new GetSubscriptionByTenantQuery(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    private static async Task<IResult> GetUsage(int tenantId, IMediator mediator)
    {
        var result = await mediator.Send(new GetUsageQuery(tenantId));
        return result.Match(onSuccess: Results.Ok, onFailure: CustomResults.Problem);
    }

    // ===== PLATFORM ENDPOINT HANDLERS =====

    private static async Task<IResult> CreateSubscription(CreateSubscriptionCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(
            subscriptionId => Results.Created($"/api/Subscriptions/tenant/{command.TenantId}", subscriptionId),
            CustomResults.Problem
        );
    }

    private static async Task<IResult> RecordPayment(RecordPaymentCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(
            paymentId => Results.Created($"/api/Subscriptions/tenant/{command.TenantId}", paymentId),
            CustomResults.Problem
        );
    }

    private static async Task<IResult> UpdateSubscription(UpdateSubscriptionCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    private static async Task<IResult> CancelSubscription(CancelSubscriptionCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
