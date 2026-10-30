using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;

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
            Assert.True(
                await SubscriptionGate.LetsThroughAsync(method, path, level),
                $"{level} stopped {method} {path}"
            );
    }

    /// <summary>
    /// The app's board follows the TV's rule: a suspended tenant still sees its prices — its TV in the window
    /// does — and a tenant down to its payment page does not.
    /// </summary>
    [Theory]
    [InlineData("/api/PriceScreens/live")]
    [InlineData("/api/PriceScreens/live/stream")]
    public async Task TheTenantsOwnBoard_ShowsWhileSuspended_ButNotWhenDownToPayment(string path)
    {
        Assert.True(await SubscriptionGate.LetsThroughAsync("GET", path, AccessLevel.ReadOnly));
        Assert.False(await SubscriptionGate.LetsThroughAsync("GET", path, AccessLevel.PaymentOnly));
    }

    /// <summary>The gate still stands for everything else — the check above is not a gate that never shuts.</summary>
    [Fact]
    public async Task TheStaffsOwnEndpoints_AreStillGated()
    {
        Assert.False(await SubscriptionGate.LetsThroughAsync("GET", "/api/Products", AccessLevel.PaymentOnly));
        Assert.False(await SubscriptionGate.LetsThroughAsync("POST", "/api/PriceScreens", AccessLevel.ReadOnly));
    }
}
