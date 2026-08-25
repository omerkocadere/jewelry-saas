using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the unique index every valuable-bearing table carries.
/// </summary>
/// <remarks>
/// <para><b>The filter is the whole point.</b> EF's SQL Server provider adds
/// <c>WHERE &lt;col&gt; IS NOT NULL</c> to a unique index over nullable columns by default, and every
/// row in these tables leaves at least two of the three discriminators null — so with that filter the
/// index matches nothing and constrains nothing. It is a silent failure: the index exists, plans use
/// it, and the only symptom is a drawer that can hold the same valuable twice.</para>
///
/// <para>Asserted here rather than trusted to review because these three declarations were collapsed
/// into <c>HasUniqueValuablePerParent</c>, and a fourth table will be added by someone who has not
/// read that method.</para>
/// </remarks>
public class ValuableIndexShapeTests
{
    public static TheoryData<Type, string> ValuableTables =>
        new()
        {
            { typeof(VaultBalance), nameof(VaultBalance.VaultId) },
            { typeof(VaultCountLine), nameof(VaultCountLine.VaultCountId) },
            { typeof(VaultTransferItem), nameof(VaultTransferItem.VaultTransferId) },
        };

    [Theory]
    [MemberData(nameof(ValuableTables))]
    public void EveryValuableTable_IsUniquePerParentAndAsset(Type entity, string parentId)
    {
        using var context = ModelOnlyContext.Create();

        var expected = new[] { parentId, "Kind", "Currency", "Purity", "GoldCoinId" };

        var index = context
            .Model.FindEntityType(entity)!
            .GetIndexes()
            .SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual(expected));

        Assert.NotNull(index);
        Assert.True(index.IsUnique);

        // Explicitly suppressed, not merely absent: null here means "no filter", which is what makes
        // SQL Server treat two NULL discriminators as equal.
        Assert.Null(index.GetFilter());
    }

    [Theory]
    [MemberData(nameof(ValuableTables))]
    public void EveryValuableTable_KeepsTheIndexNameItsMigrationCreated(Type entity, string parentId)
    {
        using var context = ModelOnlyContext.Create();

        var entityType = context.Model.FindEntityType(entity)!;
        var expected = new[] { parentId, "Kind", "Currency", "Purity", "GoldCoinId" };

        var index = entityType.GetIndexes().Single(i => i.Properties.Select(p => p.Name).SequenceEqual(expected));

        Assert.Equal(
            $"IX_{entityType.GetTableName()}_{string.Join('_', expected)}",
            index.GetDatabaseName()
        );
    }
}
