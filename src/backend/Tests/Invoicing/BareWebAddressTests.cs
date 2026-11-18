using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>The site an internet sale's invoice names is stored and printed bare: <c>www.tenant.com</c>, never <c>https://…</c>.</summary>
public class BareWebAddressTests
{
    [Theory]
    [InlineData("www.marylebonesilver.com", "www.marylebonesilver.com")]
    [InlineData("  www.marylebonesilver.com  ", "www.marylebonesilver.com")]
    [InlineData("https://www.marylebonesilver.com", "www.marylebonesilver.com")]
    [InlineData("HTTP://www.marylebonesilver.com/", "www.marylebonesilver.com")]
    [InlineData("marylebonesilver.com/", "marylebonesilver.com")]
    [InlineData("www.tenant.com/koleksiyon", "www.tenant.com/koleksiyon")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void TheAddress_LosesItsSchemeAndClosingSlash(string? typed, string stored) =>
        Assert.Equal(stored, InvoiceSellerDto.BareWebAddress(typed));
}
