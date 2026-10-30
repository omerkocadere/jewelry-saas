using KuyumSmart.Application.Subscriptions.Cancel;
using KuyumSmart.Application.Subscriptions.ChangeSeatCount;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Application.Subscriptions.Create;
using KuyumSmart.Application.Subscriptions.GetByTenant;
using KuyumSmart.Application.Subscriptions.GetUsage;
using KuyumSmart.Application.Subscriptions.RecordPayment;
using KuyumSmart.Application.Subscriptions.UndoCancellation;
using KuyumSmart.Application.Subscriptions.Update;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Endpoints;

/// <summary>
/// Subscription management endpoints.
/// Split into two groups: Admin (tenant-scoped) and Platform (SuperAdmin-only).
/// </summary>
public sealed class Subscriptions : IEndpointGroup
{
    /// <summary>What a tenant pays for, reachable whatever it pays for.</summary>
    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        // ===== ADMIN ENDPOINTS (Tenant-scoped) =====
        groupBuilder
            .MapGet(GetSubscriptionByTenant, "tenant/{tenantId}")
            .Produces<SubscriptionDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        groupBuilder
            .MapGet(GetUsage, "usage/{tenantId}")
            .Produces<UsageInfoDto>(StatusCodes.Status200OK)
            .RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy);

        // ===== PLATFORM ENDPOINTS (SuperAdmin-only) =====
        groupBuilder
            .MapPost(CreateSubscription, string.Empty)
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(RecordPayment, "record-payment")
            .Produces<int>(StatusCodes.Status201Created)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(UpdateSubscription, "update")
            .Produces(StatusCodes.Status204NoContent)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(ChangeSeatCount, "change-seat-count")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(CancelSubscription, "cancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);

        groupBuilder
            .MapPost(UndoCancellation, "undo-cancellation")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .RequireAuthorization(SecurityExtensions.SuperAdminPolicy);
    }

    // ===== ADMIN ENDPOINT HANDLERS =====

    /// <summary>Get subscription details for a tenant</summary>
    /// <remarks>
    /// Returns full subscription details including plan, billing cycle, and period history. SuperAdmin can query any
    /// tenant; TenantAdmin is restricted to their own tenant.
    /// </remarks>
    internal static async Task<IResult> GetSubscriptionByTenant(int tenantId, IMediator mediator)
    {
        var result = await mediator.Send(new GetSubscriptionByTenantQuery(tenantId));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get current usage and plan limits</summary>
    /// <remarks>
    /// Returns the tenant's current resource usage against their plan limits (e.g. product count, store count).
    /// SuperAdmin specifies tenantId explicitly; TenantAdmin uses their own tenant.
    /// </remarks>
    internal static async Task<IResult> GetUsage(int tenantId, IMediator mediator)
    {
        var result = await mediator.Send(new GetUsageQuery(tenantId));
        return result.Match(onSuccess: Results.Ok, onFailure: CustomResults.Problem);
    }

    // ===== PLATFORM ENDPOINT HANDLERS =====

    /// <summary>Create a new subscription for a tenant</summary>
    /// <remarks>
    /// Creates the tenant's subscription along with its first billing period. Fails with 409 if a subscription already
    /// exists for the tenant. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> CreateSubscription(CreateSubscriptionCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(
            subscriptionId => Results.Created($"/api/Subscriptions/tenant/{command.TenantId}", subscriptionId),
            CustomResults.Problem
        );
    }

    /// <summary>Record a manual payment for a subscription</summary>
    /// <remarks>
    /// Records a manual payment and advances the subscription to the next billing period. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> RecordPayment(RecordPaymentCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(
            paymentId => Results.Created($"/api/Subscriptions/tenant/{command.TenantId}", paymentId),
            CustomResults.Problem
        );
    }

    /// <summary>Update a subscription's plan or billing cycle</summary>
    /// <remarks>
    /// Changes the subscription plan and/or billing cycle. Takes effect on the next billing period. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> UpdateSubscription(UpdateSubscriptionCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Change the licensed seat count for a subscription</summary>
    /// <remarks>
    /// Adjusts the seat count. Cannot reduce seats below the number of currently active users. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> ChangeSeatCount(ChangeSeatCountCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Cancel subscription auto-renewal</summary>
    /// <remarks>
    /// Marks the subscription for cancellation at the end of the current billing period. Auto-renewal is disabled; the
    /// subscription remains active until the period expires. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> CancelSubscription(CancelSubscriptionCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Undo a pending subscription cancellation</summary>
    /// <remarks>
    /// Reverts a pending cancellation and re-enables auto-renewal for the subscription. Valid as long as the
    /// subscription has CancelAtPeriodEnd set. SuperAdmin only.
    /// </remarks>
    internal static async Task<IResult> UndoCancellation(UndoCancellationCommand command, IMediator mediator)
    {
        var result = await mediator.Send(command);
        return result.Match(Results.NoContent, CustomResults.Problem);
    }
}
