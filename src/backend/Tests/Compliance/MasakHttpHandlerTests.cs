using System.Net;
using KuyumSmart.Infrastructure.Services.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class MasakHttpHandlerTests
{
    /// <summary>
    /// MASAK answers the whole list as 1,2 MB of JSON in about ten seconds — and as 146 KB of gzip in a third of one.
    /// A client that does not ask for it runs into the three-second wait a sale gives MASAK on every single refresh.
    /// </summary>
    [Fact]
    public void TheClient_AsksForTheCompressedList()
    {
        using var handler = ComplianceServiceExtensions.CreateMasakHandler();

        Assert.True(handler.AutomaticDecompression.HasFlag(DecompressionMethods.GZip));
    }

    /// <summary>
    /// MASAK's firewall hands out <c>TS01…</c> cookies, and a request that carries them back is answered with a
    /// 200 "İstek Engellendi" HTML page instead of the list (measured 2026-10-12: the same request without them is
    /// answered every time). A client that keeps cookies is therefore refused on every ask after the first, until
    /// its handler is recycled — which is how the list failed to refresh every second time.
    /// </summary>
    [Fact]
    public void TheClient_KeepsNoCookies()
    {
        using var handler = ComplianceServiceExtensions.CreateMasakHandler();

        Assert.False(handler.UseCookies);
    }
}
