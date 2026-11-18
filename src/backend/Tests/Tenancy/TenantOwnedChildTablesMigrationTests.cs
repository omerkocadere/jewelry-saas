using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// The child tables take their parent's tenant. The fixture's database is created from the current model, already past
/// the migration, so its data steps are run here on temp tables of the old shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TenantOwnedChildTablesMigrationTests(SqlServerFixture fixture)
{
    /// <summary>
    /// Two parents of two tenants, three children, and a tag of each tenant: a child table as the migration finds it,
    /// its new column still empty, and the join table's second parent.
    /// </summary>
    private async Task<SqlConnection> OldShapeAsync()
    {
        // A temp table lives with its connection: everything a test does runs on this one.
        var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            """
            CREATE TABLE #parents (Id int NOT NULL, TenantId int NOT NULL);
            CREATE TABLE #tags (Id int NOT NULL, TenantId int NOT NULL);
            CREATE TABLE #children (Id int NOT NULL, ParentId int NOT NULL, TagId int NOT NULL, TenantId int NULL);
            INSERT INTO #parents VALUES (1, 6), (2, 9);
            INSERT INTO #tags VALUES (10, 6), (20, 9);
            INSERT INTO #children (Id, ParentId, TagId) VALUES (1, 1, 10), (2, 1, 10), (3, 2, 20);
            """
        );
        return connection;
    }

    /// <summary>Each child takes the tenant of its own parent, and the count finds every one under it.</summary>
    [RequiresDockerFact]
    public async Task Backfill_takes_the_parents_tenant()
    {
        await using var connection = await OldShapeAsync();

        await Run(connection, TenantOwnedChildTables.BackfillSql("#children", "#parents", "ParentId"));
        await Run(connection, TenantOwnedChildTables.GuardSql("#children", "#parents", "ParentId"));
        await Run(connection, TenantOwnedChildTables.GuardSql("#children", "#tags", "TagId"));

        Assert.Equal(
            new Dictionary<int, int>
            {
                [1] = 6,
                [2] = 6,
                [3] = 9,
            },
            await TenantsAsync(connection)
        );
    }

    /// <summary>
    /// A child whose parent is gone has no tenant to take: the count stops the migration before any column is made
    /// NOT NULL, and names the table.
    /// </summary>
    [RequiresDockerFact]
    public async Task Backfill_refuses_a_row_without_a_parent()
    {
        await using var connection = await OldShapeAsync();
        await Run(connection, "INSERT INTO #children (Id, ParentId, TagId) VALUES (4, 3, 10)");

        await Run(connection, TenantOwnedChildTables.BackfillSql("#children", "#parents", "ParentId"));
        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TenantOwnedChildTables.GuardSql("#children", "#parents", "ParentId"))
        );

        Assert.Equal(50000, stopped.Number);
        Assert.Contains("#children", stopped.Message);
        Assert.False((await TenantsAsync(connection)).ContainsKey(4));
    }

    /// <summary>
    /// A link takes its tenant from one parent; one whose other parent is another tenant's stops the migration too,
    /// before the key to that parent would refuse it with no word of why.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_link_to_another_tenants_row_stops_the_migration()
    {
        await using var connection = await OldShapeAsync();
        await Run(connection, "INSERT INTO #children (Id, ParentId, TagId) VALUES (4, 1, 20)");

        await Run(connection, TenantOwnedChildTables.BackfillSql("#children", "#parents", "ParentId"));
        await Run(connection, TenantOwnedChildTables.GuardSql("#children", "#parents", "ParentId"));
        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TenantOwnedChildTables.GuardSql("#children", "#tags", "TagId"))
        );

        Assert.Equal(50000, stopped.Number);
    }

    private static async Task<Dictionary<int, int>> TenantsAsync(SqlConnection connection)
    {
        var tenants = new Dictionary<int, int>();
        await using var select = new SqlCommand(
            "SELECT Id, TenantId FROM #children WHERE TenantId IS NOT NULL",
            connection
        );
        await using var reader = await select.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            tenants[reader.GetInt32(0)] = reader.GetInt32(1);
        return tenants;
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
