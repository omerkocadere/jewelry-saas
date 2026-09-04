using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the cutoff <see cref="VaultPositionReader"/> replays from to the database.
/// </summary>
/// <remarks>
/// <para>The position is replayed from each valuable's newest anchor, and which movements that leaves
/// is decided in SQL. It was decided in memory: the query was bounded only when <i>every</i> held
/// valuable had an anchor, so a shop that has never declared a basis — the shipping default — read
/// its whole movement table on every position read, after every fiş, for as long as it had traded.</para>
///
/// <para><b>A shape EF cannot translate fails silently in the direction that matters.</b> It would
/// either throw at runtime on a screen a jeweler opens daily, or fall back to reading the rows and
/// filtering them here, which is the behaviour this replaced. Reading the emitted SQL is the only way
/// to tell the difference without a server, and <c>ToQueryString()</c> needs a provider rather than a
/// connection — so this runs anywhere <c>dotnet test</c> does.</para>
/// </remarks>
public class UnsettledMovementsTests
{
    private static string Sql()
    {
        using var db = ModelOnlyContext.Create();

        return VaultPositionReader.Unsettled(db.VaultMovements.AsNoTracking(), db.VaultCostBases).ToQueryString();
    }

    [Fact]
    public void TheAnchorCutoffIsAppliedByTheDatabase()
    {
        var sql = Sql();

        Assert.Contains("NOT EXISTS", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("VaultCostBases", sql, StringComparison.OrdinalIgnoreCase);
        // The cutoff is the ledger's own order and never the clock's — a movement dated before an
        // anchor but written after it belongs to the replay. See VaultCostBasis.SettledThroughMovementId.
        Assert.Contains("[SettledThroughMovementId] >= ", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("[OccurredAt]", sql[sql.IndexOf("NOT EXISTS", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public void TheAssetIsMatchedOnAllFourColumns_NullsIncluded()
    {
        // Three of the four are null on any given valuable — scrap carries a karat and no currency, a
        // coin a catalog id and neither — so a plain column comparison would be UNKNOWN rather than
        // true and every anchor would stop matching the metal it was declared for. EF's null
        // semantics are what make it work, and they are what this checks is still switched on.
        var sql = Sql();

        foreach (var column in (string[])["Kind", "Currency", "Purity", "GoldCoinId"])
            Assert.Contains(column, sql, StringComparison.Ordinal);

        Assert.Contains("IS NULL", sql, StringComparison.OrdinalIgnoreCase);
    }
}
