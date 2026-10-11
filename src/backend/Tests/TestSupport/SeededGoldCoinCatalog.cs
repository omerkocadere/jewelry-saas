using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Infrastructure.Services.Valuation;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// The sarrafiye catalog as the app reads it — the real reader, over the test's own database — for a handler that
/// names the coins a test seeded.
/// </summary>
/// <remarks>
/// <see cref="StubGoldCoinCatalog"/> is for the paths that need a coin to exist and no database behind it. A report or
/// an invoice that reads a coin's code off the catalog has to find the row the test inserted, so here the catalog is
/// the production one. Its cache is a fresh one each time: nothing a test seeds afterwards is hidden by an earlier read.
/// </remarks>
internal static class SeededGoldCoinCatalog
{
    public static IGoldCoinCatalog Over(IApplicationDbContext context) =>
        new GoldCoinCatalogReader(context, new RecordingCache());
}
