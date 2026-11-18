using System.Text.RegularExpressions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>
/// What the statements a unit of work sent say about whose rows it touched: read through the tenant filter, set to one
/// tenant, with no tenant named by hand.
/// </summary>
/// <remarks>
/// What it cannot see: the <c>TenantId</c> an INSERT writes (its column list never reads <c>[TenantId] = @…</c>), and
/// raw SQL that names no table the EF way, such as <c>TrackedOrderNumbering</c>'s MERGE. A test proves those apart, by
/// reading what the work added back in the tenant's own scope.
/// </remarks>
internal static partial class TenantReads
{
    /// <summary>How EF names the parameters of a global query filter.</summary>
    private const string FilterParameter = "ef_filter__";

    /// <summary>
    /// Every tenant's table a statement reads or changes by a query is narrowed by the tenant filter, and every tenant
    /// the statements name is <paramref name="tenant"/>: no ignore lifted the filter, nothing reached another tenant's
    /// rows.
    /// <paramref name="read"/> are tables the work must have read, so work that read nothing never passes.
    /// </summary>
    public static void AssertEveryReadFilteredTo(
        SqlServerFixture fixture,
        int tenant,
        IEnumerable<SentStatement> sent,
        IReadOnlyCollection<string> read
    )
    {
        var tenantTables = TenantTables(fixture);
        var queried = new HashSet<string>();
        foreach (var statement in sent)
        {
            foreach (Match source in QueriedTable().Matches(statement.Sql))
            {
                var table = source.Groups["table"].Value;
                if (!tenantTables.Contains(table))
                    continue;

                queried.Add(table);
                var alias = Regex.Escape(source.Groups["alias"].Value);
                Assert.True(
                    Regex.IsMatch(statement.Sql, $@"\[{alias}\]\.\[TenantId\] = @{FilterParameter}\w+"),
                    $"[{table}] read without the tenant filter:\n{statement.Sql}"
                );
            }

            foreach (Match comparison in TenantComparison().Matches(statement.Sql))
                Assert.Equal(tenant, statement.Parameters[comparison.Groups["parameter"].Value]);
        }

        Assert.Superset(read.ToHashSet(), queried);
    }

    /// <summary><c>TenantId</c> is compared with the filter's value alone: no tenant is written by hand.</summary>
    public static void AssertNoTenantWrittenByHand(IEnumerable<SentStatement> sent)
    {
        foreach (var statement in sent)
        {
            foreach (Match comparison in TenantComparison().Matches(statement.Sql))
            {
                var parameter = comparison.Groups["parameter"].Value;
                Assert.True(
                    parameter.StartsWith(FilterParameter, StringComparison.Ordinal),
                    $"TenantId compared with @{parameter}, not the filter:\n{statement.Sql}"
                );
            }
        }
    }

    /// <summary>Whether <paramref name="statement"/> reads <paramref name="table"/> past the tenant filter.</summary>
    /// <remarks>For the one statement a test expects to cross tenants: the named platform lookup before the
    /// work.</remarks>
    public static bool ReadsPastTheFilter(SentStatement statement, string table) =>
        QueriedTable()
            .Matches(statement.Sql)
            .Any(source =>
                source.Groups["table"].Value == table
                && !Regex.IsMatch(
                    statement.Sql,
                    $@"\[{Regex.Escape(source.Groups["alias"].Value)}\]\.\[TenantId\] = @{FilterParameter}\w+"
                )
            );

    /// <summary>The tables the tenant filter narrows: every tenant's entity, and the accounts.</summary>
    private static HashSet<string?> TenantTables(SqlServerFixture fixture)
    {
        using var model = fixture.CreateContext(DataScope.None);
        return model
            .Model.GetEntityTypes()
            .Where(t =>
                typeof(ITenantEntity).IsAssignableFrom(t.ClrType)
                || typeof(IMayBelongToTenant).IsAssignableFrom(t.ClrType)
            )
            .Select(t => t.GetTableName())
            .ToHashSet();
    }

    /// <summary>A table a statement reads: <c>FROM [Invoices] AS [i]</c>, or the same after a <c>JOIN</c>.</summary>
    [GeneratedRegex(@"(?:FROM|JOIN) \[(?<table>\w+)\] AS \[(?<alias>\w+)\]")]
    private static partial Regex QueriedTable();

    [GeneratedRegex(@"\[TenantId\] = @(?<parameter>\w+)")]
    private static partial Regex TenantComparison();
}
