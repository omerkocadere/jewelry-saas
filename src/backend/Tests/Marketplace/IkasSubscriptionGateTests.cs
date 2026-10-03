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
    [InlineData("/api/marketplace/ikas/orders/o-1/invoice/preview")]
    [InlineData("/api/marketplace/ikas/orders/o-1/invoice/file")]
    [InlineData("/api/marketplace/invoicing/unresolved")]
    // How it invoices, as the route is spelled: the group is named Invoicing, and a path is matched whatever its case.
    [InlineData("/api/Invoicing/settings")]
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

    /// <summary>Issuing an invoice is a write like any other: a suspended shop issues none, by hand or otherwise.</summary>
    [Theory]
    [InlineData("POST", "/api/marketplace/ikas/orders/o-1/invoice")]
    [InlineData("POST", "/api/marketplace/ikas/orders/o-1/invoice/refresh")]
    [InlineData("PUT", "/api/marketplace/invoicing/auto-issue")]
    [InlineData("PUT", "/api/Invoicing/settings")]
    [InlineData("PUT", "/api/Invoicing/mode")]
    [InlineData("PUT", "/api/Invoicing/payflex")]
    [InlineData("DELETE", "/api/Invoicing/payflex")]
    // A fiş's invoice: the counter is closed to a suspended shop altogether, its reads included.
    [InlineData("POST", "/api/Sales/1/invoice")]
    [InlineData("POST", "/api/Sales/1/invoice/refresh")]
    [InlineData("GET", "/api/Sales/1/invoice/file")]
    public async Task ASuspendedShop_CannotInvoiceOrChangeHowItInvoices(string method, string path) =>
        Assert.False(await SubscriptionGate.LetsThroughAsync(method, path, AccessLevel.ReadOnly));
}
