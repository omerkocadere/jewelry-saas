using System.Security.Claims;
using KuyumSmart.Api.Common;
using KuyumSmart.Api.Extensions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Authentication;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// A budget the whole tenant shares — saving a channel's credentials, queueing AI renders — runs before authorization,
/// so only a caller the endpoint admits may spend it. A StoreStaff's five refused calls must never lock the owner out.
/// </summary>
public class TenantRateBudgetTests
{
    private static readonly RateLimit Budget = new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) };

    private static HttpContext Caller(int? tenantId, params string[] roles)
    {
        var claims = roles.Select(role => new Claim(ClaimTypes.Role, role)).ToList();
        if (tenantId is { } id)
            claims.Add(new Claim(ClaimsPrincipalExtensions.TenantIdClaimType, id.ToString()));

        return new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
    }

    [Fact]
    public void TheOwner_SpendsTheTenantsBudget()
    {
        var partition = RateLimitingExtensions.TenantBucket(
            Caller(7, Roles.TenantAdmin),
            Budget,
            SecurityExtensions.TenantAdminRoles
        );

        Assert.Equal("tenant:7", partition.PartitionKey);
    }

    [Theory]
    [InlineData(Roles.StoreStaff)]
    [InlineData(Roles.StockOfficer)]
    public void ATenantMemberTheEndpointRefuses_SpendsNothing(string role)
    {
        var partition = RateLimitingExtensions.TenantBucket(
            Caller(7, role),
            Budget,
            SecurityExtensions.TenantAdminRoles
        );

        Assert.NotEqual("tenant:7", partition.PartitionKey);
        using var limiter = partition.Factory(partition.PartitionKey);
        for (var i = 0; i < 10; i++)
            Assert.True(limiter.AttemptAcquire().IsAcquired);
    }

    [Fact]
    public void ACallerWithNoTenant_SpendsNothing() =>
        Assert.NotEqual(
            "tenant:7",
            RateLimitingExtensions
                .TenantBucket(Caller(null, Roles.SuperAdmin), Budget, SecurityExtensions.TenantAdminRoles)
                .PartitionKey
        );

    /// <summary>The render budget is the store managers': a StockOfficer queues renders and spends it, as the owner does.</summary>
    [Fact]
    public void AStockOfficer_SpendsTheRenderBudget() =>
        Assert.Equal(
            "tenant:7",
            RateLimitingExtensions
                .TenantBucket(Caller(7, Roles.StockOfficer), Budget, SecurityExtensions.CanManageStoreRoles)
                .PartitionKey
        );
}
