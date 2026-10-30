using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A piece's six text columns and its JSON list of extra options became one row per value. The fixture's database is
/// created from the current model, already past the migration, so its data steps are run here on temp tables of the
/// old shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class LineChoicesMigrationTests(SqlServerFixture fixture)
{
    /// <summary>
    /// The old shape, as the migration finds it: the charm necklace (two figure options, a chain, a length), a bracelet
    /// sold in one length and no plating, the tenant's mappings, and five pieces — the necklace in full, a plating no
    /// option holds, a joined text of more parts than options, one of blanks, and one whose extras are a number and a
    /// text longer than the 4000 characters a JSON path reads by default.
    /// </summary>
    private static async Task<SqlConnection> OldShapeAsync(string connectionString)
    {
        // A temp table lives with its connection: everything a test does runs on this one.
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            """
            CREATE TABLE #l (Id int NOT NULL, TenantId int NOT NULL, CatalogProductId int NULL,
                             Figure nvarchar(200) NULL, ChainType nvarchar(200) NULL, Size nvarchar(200) NULL,
                             Plating nvarchar(200) NULL, StoneStyle nvarchar(200) NULL, DesignTemplate nvarchar(200) NULL,
                             ExtraOptions nvarchar(max) NOT NULL DEFAULT N'[]');
            CREATE TABLE #p (Id int NOT NULL, TenantId int NOT NULL, Variants nvarchar(max) NOT NULL);
            CREATE TABLE #m (TenantId int NOT NULL, VariantTypeName nvarchar(200) COLLATE Latin1_General_100_BIN2 NOT NULL,
                             Field int NOT NULL);
            CREATE TABLE #c (Id int IDENTITY NOT NULL, TenantId int NOT NULL, TrackedOrderLineId int NOT NULL,
                             Field int NOT NULL, [Option] nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL,
                             Value nvarchar(200) NOT NULL, Position int NOT NULL);
            INSERT INTO #p VALUES
                (1, 6, N'[{"Name":"1. CHARM","Values":["NAZAR","KALP","A"]},{"Name":"Zincir Çeşidi","Values":["Forse"]},{"Name":"2. CHARM","Values":["KALP","B"]},{"Name":"Zincir Uzunluğu","Values":["50 cm","60 cm"]}]'),
                (2, 6, N'[{"Name":"Bileklik Ölçüsü","Values":["16 cm"]}]');
            INSERT INTO #m VALUES
                (6, N'1. CHARM', 2), (6, N'2. CHARM', 2), (6, N'Zincir Çeşidi', 3), (6, N'Zincir Uzunluğu', 4),
                (6, N'Bileklik Ölçüsü', 4);
            INSERT INTO #l (Id, TenantId, CatalogProductId, Figure, ChainType, Size, Plating, ExtraOptions) VALUES
                (1, 6, 1, N'NAZAR, KALP', N'Forse', N'60  cm', NULL, N'[{"Name":"Hediye paketi","Value":"Kutulu"}]'),
                (2, 6, 2, NULL, NULL, NULL, N'GOLD', N'[]'),
                (3, 6, 1, N'A, B, C', NULL, NULL, NULL, N'[]'),
                (4, 6, 1, N' ', NULL, N'', NULL, N'[{"Name":"Not","Value":"  "}]'),
                (5, 6, NULL, NULL, NULL, NULL, NULL,
                 N'[{"Name":"Adet","Value":2},{"Name":"Not","Value":"' + REPLICATE(CAST(N'a' AS nvarchar(max)), 4100) + N'"}]');
            """
        );
        await Run(connection, LineChoices.FillChoicesSql("#l", "#p", "#m", "#c"));
        return connection;
    }

    /// <summary>
    /// The necklace's joined charms split under their options in option order, the chain and the length under theirs —
    /// the length in its one spelling — and the gift option as an Ignored row named by it, in that order. A piece of
    /// blanks gives no row.
    /// </summary>
    [RequiresDockerFact]
    public async Task EveryColumn_BecomesRows_UnderItsOption()
    {
        await using var connection = await OldShapeAsync(fixture.ConnectionString);

        var rows = await RowsAsync(connection);

        Assert.Equal(
            [
                (6, 2, "1. CHARM", "NAZAR", 0),
                (6, 2, "2. CHARM", "KALP", 1),
                (6, 3, "Zincir Çeşidi", "Forse", 2),
                (6, 4, "Zincir Uzunluğu", "60 cm", 3),
                (6, 8, "Hediye paketi", "Kutulu", 4),
            ],
            rows[1]
        );
        Assert.False(rows.ContainsKey(4));
    }

    /// <summary>A plating on a product sold in none is kept, under no option.</summary>
    [RequiresDockerFact]
    public async Task AValueNoOptionHolds_KeepsItWithNoOption()
    {
        await using var connection = await OldShapeAsync(fixture.ConnectionString);

        var rows = await RowsAsync(connection);

        Assert.Equal([(6, 5, (string?)null, "GOLD", 0)], rows[2]);
    }

    /// <summary>A third part of a product with two options keeps its value with no option, and the count still holds.</summary>
    [RequiresDockerFact]
    public async Task ExtraParts_KeepTheirValue_WithNoOption()
    {
        await using var connection = await OldShapeAsync(fixture.ConnectionString);

        var rows = await RowsAsync(connection);
        await Run(connection, LineChoices.GuardSql("#l", "#p", "#m", "#c"));

        Assert.Equal([(6, 2, "1. CHARM", "A", 0), (6, 2, "2. CHARM", "B", 1), (6, 2, (string?)null, "C", 2)], rows[3]);
    }

    /// <summary>
    /// An extra whose value is a number keeps it as its text, and a long text keeps its first 200 characters: both are
    /// values the tenant can read.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnExtraOfANumberOrALongText_IsKeptAsText()
    {
        await using var connection = await OldShapeAsync(fixture.ConnectionString);

        var rows = await RowsAsync(connection);
        await Run(connection, LineChoices.GuardSql("#l", "#p", "#m", "#c"));

        Assert.Equal([(6, 8, "Adet", "2", 0), (6, 8, "Not", new string('a', 200), 1)], rows[5]);
    }

    /// <summary>
    /// An extra whose value is no text at all — an object — has no row to become; the count says so and the columns stay.
    /// </summary>
    [RequiresDockerFact]
    public async Task AnExtraWhoseValueIsNoText_StopsTheMigration()
    {
        await using var connection = await OldShapeAsync(fixture.ConnectionString);
        await Run(
            connection,
            """
            DELETE FROM #c;
            INSERT INTO #l (Id, TenantId, ExtraOptions) VALUES (6, 6, N'[{"Name":"Ölçü","Value":{"cm":60}}]');
            """
        );
        await Run(connection, LineChoices.FillChoicesSql("#l", "#p", "#m", "#c"));

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, LineChoices.GuardSql("#l", "#p", "#m", "#c"))
        );
        Assert.Equal(50000, stopped.Number);
    }

    /// <summary>Each piece takes the tenant number of its own order.</summary>
    [RequiresDockerFact]
    public async Task APiece_TakesItsOrdersTenant()
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            """
            CREATE TABLE #o (Id int NOT NULL, TenantId int NOT NULL);
            CREATE TABLE #pieces (Id int NOT NULL, TrackedOrderId int NOT NULL, TenantId int NOT NULL DEFAULT 0);
            INSERT INTO #o VALUES (1, 6), (2, 9);
            INSERT INTO #pieces (Id, TrackedOrderId) VALUES (1, 1), (2, 1), (3, 2);
            """
        );

        await Run(connection, LineChoices.FillLineTenantSql("#pieces", "#o"));

        var tenants = new Dictionary<int, int>();
        await using var select = new SqlCommand("SELECT Id, TenantId FROM #pieces", connection);
        await using var reader = await select.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            tenants[reader.GetInt32(0)] = reader.GetInt32(1);
        Assert.Equal(
            new Dictionary<int, int>
            {
                [1] = 6,
                [2] = 6,
                [3] = 9,
            },
            tenants
        );
    }

    /// <summary>A value with no row stops the migration before a column is dropped.</summary>
    [RequiresDockerFact]
    public async Task TheGuard_StopsTheDrop_WhenARowIsMissing()
    {
        await using var connection = await OldShapeAsync(fixture.ConnectionString);
        await Run(connection, "DELETE FROM #c WHERE TrackedOrderLineId = 3 AND Value = N'C'");

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, LineChoices.GuardSql("#l", "#p", "#m", "#c"))
        );
        Assert.Equal(50000, stopped.Number);
    }

    /// <summary>The way back writes each column from its rows, two values joined as the column held them.</summary>
    [RequiresDockerFact]
    public async Task TheWayBack_RebuildsTheColumns()
    {
        await using var connection = await OldShapeAsync(fixture.ConnectionString);
        await Run(
            connection,
            """
            UPDATE #l SET Figure = NULL, ChainType = NULL, Size = NULL, Plating = NULL, StoneStyle = NULL,
                          DesignTemplate = NULL, ExtraOptions = N'[]'
            """
        );

        await Run(connection, LineChoices.RestoreColumnsSql("#l", "#c"));

        await using var select = new SqlCommand(
            "SELECT Figure, ChainType, Size, Plating, StoneStyle, DesignTemplate, ExtraOptions FROM #l WHERE Id = 1",
            connection
        );
        await using var reader = await select.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("NAZAR, KALP", reader.GetString(0));
        Assert.Equal("Forse", reader.GetString(1));
        Assert.Equal("60 cm", reader.GetString(2));
        Assert.True(reader.IsDBNull(3));
        Assert.True(reader.IsDBNull(4));
        Assert.True(reader.IsDBNull(5));
        Assert.Equal("""[{"Name":"Hediye paketi","Value":"Kutulu"}]""", reader.GetString(6));
    }

    /// <summary>The rows written, by piece, in their order.</summary>
    private static async Task<Dictionary<int, List<(int, int, string?, string, int)>>> RowsAsync(
        SqlConnection connection
    )
    {
        var rows = new Dictionary<int, List<(int, int, string?, string, int)>>();
        await using var select = new SqlCommand(
            "SELECT TrackedOrderLineId, TenantId, Field, [Option], Value, Position FROM #c ORDER BY TrackedOrderLineId, Position",
            connection
        );
        await using var reader = await select.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var line = reader.GetInt32(0);
            if (!rows.TryGetValue(line, out var list))
                rows[line] = list = [];
            list.Add(
                (
                    reader.GetInt32(1),
                    reader.GetInt32(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.GetString(4),
                    reader.GetInt32(5)
                )
            );
        }
        return rows;
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
