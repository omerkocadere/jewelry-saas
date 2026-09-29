using System.Security.Claims;
using KuyumSmart.Api.Middleware;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Subscriptions.Common;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuyumSmart.Tests.PriceScreens;

/// <summary>
/// A TV's browser may also hold a staff session — a mini-PC behind the TV, a laptop that doubles as
/// the counter. The subscription gate sees that session, not the TV, so it must leave the TV's own
/// endpoints alone: the screen decides its pause itself, and a 402 would send the TV to /payment.
/// </summary>
public class PriceScreenSubscriptionGateTests
{
    [Theory]
    [InlineData("GET", "/api/PriceScreens/screen")]
    [InlineData("GET", "/api/PriceScreens/screen/stream")]
    [InlineData("POST", "/api/PriceScreens/screen/pairing")]
    [InlineData("POST", "/api/PriceScreens/screen/pairing/complete")]
    public async Task ATvIsNeverJudgedByTheStaffSessionItsBrowserHolds(string method, string path)
    {
        foreach (var level in new[] { AccessLevel.PaymentOnly, AccessLevel.ReadOnly })
            Assert.True(await ReachesTheEndpointAsync(method, path, level), $"{level} stopped {method} {path}");
    }

    /// <summary>
    /// The app's board follows the TV's rule: a suspended shop still sees its prices — its TV in the window
    /// does — and a shop down to its payment page does not.
    /// </summary>
    [Theory]
    [InlineData("/api/PriceScreens/live")]
    [InlineData("/api/PriceScreens/live/stream")]
    public async Task TheShopsOwnBoard_ShowsWhileSuspended_ButNotWhenDownToPayment(string path)
    {
        Assert.True(await ReachesTheEndpointAsync("GET", path, AccessLevel.ReadOnly));
        Assert.False(await ReachesTheEndpointAsync("GET", path, AccessLevel.PaymentOnly));
    }

    /// <summary>The gate still stands for everything else — the check above is not a gate that never shuts.</summary>
    [Fact]
    public async Task TheStaffsOwnEndpoints_AreStillGated()
    {
        Assert.False(await ReachesTheEndpointAsync("GET", "/api/Products", AccessLevel.PaymentOnly));
        Assert.False(await ReachesTheEndpointAsync("POST", "/api/PriceScreens", AccessLevel.ReadOnly));
    }

    private static async Task<bool> ReachesTheEndpointAsync(string method, string path, AccessLevel level)
    {
        var reached = false;
        var middleware = new SubscriptionStatusMiddleware(
            _ =>
            {
                reached = true;
                return Task.CompletedTask;
            },
            NullLogger<SubscriptionStatusMiddleware>.Instance
        );

        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", "7")], "Identity.Application")),
        };
        context.Request.Method = method;
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(
            context,
            new FixedSubscription(level, SubscriptionStatus.Overdue),
            FakeCurrentUser.OnTenant(7),
            new FakeLocalizer()
        );
        return reached;
    }
}
