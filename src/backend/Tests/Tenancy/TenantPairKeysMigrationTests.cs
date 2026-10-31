using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// A key becomes the pair only over rows that already point at their own tenant's parent. The fixture's database is
/// created from the current model, already past the migration, so its count is run here on temp tables of the old
/// shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TenantPairKeysMigrationTests(SqlServerFixture fixture)
{
    /// <summary>
    /// Two parents of two tenants, and a row of each pointing at its own — one row naming no parent at all.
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
            CREATE TABLE #rows (Id int NOT NULL, TenantId int NOT NULL, ParentId int NULL);
            INSERT INTO #parents VALUES (1, 6), (2, 9);
            INSERT INTO #rows VALUES (1, 6, 1), (2, 9, 2), (3, 6, NULL);
            """
        );
        return connection;
    }

    /// <summary>Every row names its own tenant's parent, or none: the count lets the key change.</summary>
    [RequiresDockerFact]
    public async Task Rows_that_point_at_their_own_tenant_pass()
    {
        await using var connection = await OldShapeAsync();

        var guard = await Record.ExceptionAsync(() =>
            Run(connection, TenantPairKeys.GuardSql("#rows", "#parents", "ParentId"))
        );

        Assert.Null(guard);
    }

    /// <summary>
    /// A row of tenant 6 pointing at tenant 9's parent stops the migration before any key is dropped, and the message
    /// names the table, the parent and the column.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_row_pointing_at_another_tenants_parent_stops_the_migration()
    {
        await using var connection = await OldShapeAsync();
        await Run(connection, "INSERT INTO #rows VALUES (4, 6, 2)");

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TenantPairKeys.GuardSql("#rows", "#parents", "ParentId"))
        );

        Assert.Equal(50000, stopped.Number);
        Assert.Equal(
            "TenantPairKeys: 1 rows of #rows point at a #parents row of another tenant by ParentId; "
                + "no key is changed.",
            stopped.Message
        );
    }

    /// <summary>A row whose parent is gone names no tenant's parent either: it stops the migration too.</summary>
    [RequiresDockerFact]
    public async Task A_row_whose_parent_is_gone_stops_the_migration()
    {
        await using var connection = await OldShapeAsync();
        await Run(connection, "INSERT INTO #rows VALUES (4, 6, 3)");

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TenantPairKeys.GuardSql("#rows", "#parents", "ParentId"))
        );

        Assert.Equal(50000, stopped.Number);
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
