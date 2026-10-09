using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// The indexes a drawer's history is read through, and the one statement that pages it.
/// </summary>
/// <remarks>
/// <para><b>A lost include fails silently.</b> The page query was measured on drawers of three and
/// sixty thousand movements: every access is an index seek and nothing goes back to the table, because
/// the headers are read in key order and the includes carry every column a filter — and the tenant
/// filter — reads. Drop one and the answer stays right while each read turns into a lookup per row,
/// which no functional test notices. So the shapes are pinned here.</para>
///
/// <para><c>VaultTransactionPagingTests</c> pins what the query returns; this pins that it pages
/// headers in index order and never groups the drawer's movements.</para>
/// </remarks>
public class VaultTransactionIndexTests
{
    private const string Sourced = "[SourceId] IS NOT NULL";

    public static TheoryData<Type, string[], string[], string?, bool> Indexes =>
        new()
        {
            // The page.
            { typeof(VaultTransaction), ["VaultId", "OccurredAt", "Id"], ["SourceKind", "SourceId", "TenantId"], null, false },
            // One header per drawer and source.
            { typeof(VaultTransaction), ["VaultId", "SourceKind", "SourceId"], [], Sourced, true },
            // A source's headers on every drawer.
            { typeof(VaultTransaction), ["SourceKind", "SourceId"], [], Sourced, false },
            // A header's movements — the foreign key's own index.
            { typeof(VaultMovement), ["VaultTransactionId", "VaultId"], [], null, false },
            // The type filter.
            { typeof(VaultMovement), ["VaultId", "MovementType", "OccurredAt", "Id"], ["VaultTransactionId", "TenantId"], null, false },
            // The person filter and its picker.
            { typeof(VaultMovement), ["VaultId", "ActorId", "OccurredAt", "Id"], ["VaultTransactionId", "TenantId"], null, false },
            // The date filter, and the Kasa card's clock.
            { typeof(VaultMovement), ["VaultId", "OccurredAt", "Id"], ["VaultTransactionId", "TenantId"], null, false },
            // The valuable filter, and the running balance's range: the quantity rides in the index.
            {
                typeof(VaultMovement),
                ["VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id"],
                ["VaultTransactionId", "MovementType", "Quantity", "TenantId"],
                null,
                false
            },
        };

    [Theory]
    [MemberData(nameof(Indexes))]
    public void TheHistoryReads_AreCoveredByTheirIndex(
        Type entity,
        string[] key,
        string[] included,
        string? filter,
        bool unique
    )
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
        Assert.Equal(filter, index.GetFilter());
        Assert.Equal(unique, index.IsUnique);
    }

    [Fact]
    public void AMovement_PointsAtItsTransactionAndItsDrawerTogether()
    {
        using var context = ModelOnlyContext.Create();

        var foreignKey = Assert.Single(
            context.Model.FindEntityType(typeof(VaultMovement))!.GetForeignKeys(),
            fk => fk.PrincipalEntityType.ClrType == typeof(VaultTransaction)
        );

        Assert.Equal(["VaultTransactionId", "VaultId"], foreignKey.Properties.Select(p => p.Name));
        Assert.Equal(["Id", "VaultId"], foreignKey.PrincipalKey.Properties.Select(p => p.Name));
        Assert.True(foreignKey.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void ThePage_IsARangeOfHeaders_InIndexOrder()
    {
        using var context = ModelOnlyContext.Create();

        // ToQueryString throws on anything EF would evaluate on the client, so reaching the text at
        // all says the whole thing translated.
        var sql = GetVaultTransactionsQueryHandler
            .Heads(context, new GetVaultTransactionsQuery { VaultId = 5 }, [5])
            .Skip(20)
            .Take(10)
            .ToQueryString();

        Assert.Contains("FROM [VaultTransactions]", sql);
        Assert.DoesNotContain("[VaultMovements]", sql);
        Assert.DoesNotContain("[SaleDocuments]", sql);
        Assert.DoesNotContain("GROUP BY", sql);
        Assert.Matches(@"ORDER BY \[(\w+)\]\.\[OccurredAt\] DESC, \[\1\]\.\[Id\] DESC", sql);
        Assert.Contains("OFFSET", sql);
    }

    [Fact]
    public void AFilterOnWhatMoved_IsASemiJoinOntoTheMovements_AndNeverTheHeadersTime()
    {
        using var context = ModelOnlyContext.Create();

        var sql = GetVaultTransactionsQueryHandler
            .Heads(
                context,
                new GetVaultTransactionsQuery
                {
                    VaultId = 5,
                    AssetKind = ValuableKind.Cash,
                    AssetCurrency = SettlementUnit.TRY,
                    MovementType = VaultMovementType.SaleTender,
                    From = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
                    OrderBy = GetVaultTransactionsQuery.OldestFirst,
                },
                [5]
            )
            .ToQueryString();

        Assert.Contains("FROM [VaultMovements]", sql);
        Assert.DoesNotContain("UNION", sql);
        Assert.DoesNotContain("GROUP BY", sql);
        Assert.Matches(@"ORDER BY \[(\w+)\]\.\[OccurredAt\], \[\1\]\.\[Id\]", sql);
    }

    [Fact]
    public void ADateAlone_AlsoMatchesTheHeadersOwnTime_AsAUnion()
    {
        using var context = ModelOnlyContext.Create();

        var sql = GetVaultTransactionsQueryHandler
            .Heads(
                context,
                new GetVaultTransactionsQuery
                {
                    VaultId = 5,
                    To = new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
                },
                [5]
            )
            .ToQueryString();

        Assert.Contains("UNION ALL", sql);
        Assert.Contains("FROM [VaultMovements]", sql);
        Assert.DoesNotContain("GROUP BY", sql);
    }
}
