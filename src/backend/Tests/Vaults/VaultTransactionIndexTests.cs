using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The indexes a drawer's history is read through, and the one statement that reads it.
/// </summary>
/// <remarks>
/// <para><b>A lost include fails silently.</b> The page query was measured against thirty thousand
/// movements: every access is an index seek and nothing goes back to the table, because the keys are
/// in GROUP BY order and the includes carry every column a filter — and the tenant filter — reads.
/// Drop one and the answer stays right while each read turns into a lookup per movement, which no
/// functional test notices. So the shapes are pinned here.</para>
///
/// <para><c>VaultTransactionPagingTests</c> pins what the query returns; this pins that it is one
/// statement, grouped the way the index is ordered.</para>
/// </remarks>
public class VaultTransactionIndexTests
{
    public static TheoryData<Type, string[], string[]> Indexes =>
        new()
        {
            {
                typeof(VaultMovement),
                ["VaultId", "SourceKind", "SourceId", "OccurredAt"],
                ["MovementType", "Kind", "Currency", "Purity", "GoldCoinId", "TenantId"]
            },
            {
                typeof(VaultMovement),
                ["VaultId", "OccurredAt", "Id"],
                ["SourceId", "TenantId"]
            },
            {
                typeof(VaultMovement),
                ["VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id"],
                ["SourceKind", "SourceId", "MovementType", "TenantId"]
            },
            {
                typeof(SaleDocument),
                ["VaultId", "OccurredAt"],
                ["TenantId"]
            },
        };

    [Theory]
    [MemberData(nameof(Indexes))]
    public void TheHistoryReads_AreCoveredByTheirIndex(Type entity, string[] key, string[] included)
    {
        using var context = ModelOnlyContext.Create();

        // The design-time model: included columns are a migration concern and the runtime model drops them.
        var index = context
            .GetService<IDesignTimeModel>()
            .Model.FindEntityType(entity)!
            .GetIndexes()
            .SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual(key));

        Assert.NotNull(index);
        Assert.Equal(included.Order(), (index.GetIncludeProperties() ?? []).Order());
        Assert.Null(index.GetFilter());
    }

    [Fact]
    public void TheKeyQuery_IsOneStatement_GroupedInIndexOrder()
    {
        using var context = ModelOnlyContext.Create();

        var query = new GetVaultTransactionsQuery
        {
            VaultId = 5,
            AssetKind = ValuableKind.Cash,
            AssetCurrency = SettlementUnit.TRY,
        };

        // ToQueryString throws on anything EF would evaluate on the client, so reaching the text at
        // all says the grouping, the semi-join and the union translated.
        var sql = TransactionKeys.For(context, query).Ordered(oldestFirst: false).Skip(20).Take(10).ToQueryString();

        Assert.Contains("GROUP BY [v].[SourceKind], [v].[SourceId]", sql);
        Assert.Contains("UNION ALL", sql);
        Assert.Contains("OFFSET", sql);
        Assert.Matches(@"ORDER BY \[(\w+)\]\.\[OccurredAt\] DESC, \[\1\]\.\[Kind\] DESC, \[\1\]\.\[Id\] DESC", sql);
    }

    [Fact]
    public void AFisThatMovedNothingHere_IsListedOnlyWithoutAFilterOnWhatMoved()
    {
        using var context = ModelOnlyContext.Create();

        var unfiltered = TransactionKeys.For(context, new GetVaultTransactionsQuery { VaultId = 5 }).ToQueryString();
        var byType = TransactionKeys
            .For(context, new GetVaultTransactionsQuery { VaultId = 5, MovementType = VaultMovementType.Reversal })
            .ToQueryString();

        Assert.Contains("FROM [SaleDocuments]", unfiltered);
        Assert.DoesNotContain("FROM [SaleDocuments]", byType);
    }
}
