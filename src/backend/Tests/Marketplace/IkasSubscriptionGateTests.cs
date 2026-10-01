using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Marketplace;

/// <summary>
/// A suspended shop keeps read-only access — and for a shop that bought only the online orders, the orders are all
/// there is to read. Connecting, replacing or removing the store stays closed, as every write does.
/// </summary>
public class IkasSubscriptionGateTests
{
    [Theory]
    [InlineData("/api/marketplace/ikas/connection")]
    [InlineData("/api/marketplace/ikas/orders")]
    [InlineData("/api/marketplace/ikas/orders/counts")]
    [InlineData("/api/marketplace/ikas/orders/o-1")]
    [InlineData("/api/marketplace/ikas/orders/o-1/invoices/inv-1/file")]
    public async Task ASuspendedShop_StillReadsItsOrders_ButNotWhenDownToPayment(string path)
    {
        Assert.True(await SubscriptionGate.LetsThroughAsync("GET", path, AccessLevel.ReadOnly));
        Assert.False(await SubscriptionGate.LetsThroughAsync("GET", path, AccessLevel.PaymentOnly));
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task ASuspendedShop_CannotChangeItsConnection(string method) =>
        Assert.False(await SubscriptionGate.LetsThroughAsync(method, "/api/marketplace/ikas/connection", AccessLevel.ReadOnly));
}
