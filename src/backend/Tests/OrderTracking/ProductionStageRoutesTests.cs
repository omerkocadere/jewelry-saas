using KuyumSmart.Api.Extensions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// Who reaches the production stages: every tenant role adds one by its name, from the stage pickers; renaming,
/// recolouring, deleting and counting the pieces that stand on a stage stay the owner's.
/// </summary>
/// <remarks>
/// The route table is the one startup builds (<see cref="RouteTable"/>); the host is never started and no database is opened.
/// </remarks>
public class ProductionStageRoutesTests
{
    private const string Add = "/api/order-tracking/stages/add";
    private const string Save = "/api/order-tracking/stages";
    private const string Delete = "/api/order-tracking/stages/delete";
    private const string Pieces = "/api/order-tracking/stages/pieces";

    [Fact]
    public async Task AddingAStage_IsEveryTenantRoles()
    {
        // Fails if: the add route moves to the owner group (the pickers could no longer add for a staff role).
        Assert.Equal([SecurityExtensions.AnyTenantRolePolicy], await RouteTable.PoliciesOfAsync(HttpMethods.Post, Add));
    }

    [Theory]
    [InlineData("POST", Save)]
    [InlineData("POST", Delete)]
    [InlineData("POST", Pieces)]
    public async Task ChangingAndDeletingStages_IsTheOwners(string method, string route)
    {
        // Fails if: the save, the delete or the count moves to the staff group.
        Assert.Equal([SecurityExtensions.TenantAdminPolicy], await RouteTable.PoliciesOfAsync(method, route));
    }

    [Theory]
    [InlineData(Roles.StoreStaff)]
    [InlineData(Roles.StockOfficer)]
    public async Task AStaffRole_AddsAStage_ButNeitherRenamesNorDeletesOne(string role)
    {
        // Fails if: the add route moves to the owner group, or save/delete/count move to the staff group.
        Assert.True(await RouteTable.RoleReachesAsync(role, HttpMethods.Post, Add));
        Assert.False(await RouteTable.RoleReachesAsync(role, HttpMethods.Post, Save));
        Assert.False(await RouteTable.RoleReachesAsync(role, HttpMethods.Post, Delete));
        Assert.False(await RouteTable.RoleReachesAsync(role, HttpMethods.Post, Pieces));
    }

    [Fact]
    public async Task TheOwner_ReachesEveryStageRoute()
    {
        // Fails if: a stage route is gated on something the owner's role does not hold.
        foreach (var route in new[] { Add, Save, Delete, Pieces })
            Assert.True(await RouteTable.RoleReachesAsync(Roles.TenantAdmin, HttpMethods.Post, route));
    }
}
