using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The mark "Güncellendi" moved from the piece to the order. The fixture's database is created from the current model,
/// already past the migration, so the migration's data step is run here on two temp tables of the old shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderMarkMigrationTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Early = new(2026, 10, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Late = new(2026, 10, 20, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// An order whose pieces were marked at 10:00 and 09:00 is marked from 09:00 — the moment the tenant first marked any of
    /// it; an order with no marked piece stays unmarked.
    /// </summary>
    [RequiresDockerFact]
    public async Task PieceMarks_CarryToTheOrder_AsTheEarliest()
    {
        // A temp table lives with its connection: everything below runs on this one.
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        await Run(
            connection,
            """
            CREATE TABLE #o (Id int NOT NULL, MarkedUpdatedAt datetimeoffset NULL);
            CREATE TABLE #l (TrackedOrderId int NOT NULL, MarkedUpdatedAt datetimeoffset NULL);
            INSERT INTO #o (Id) VALUES (1), (2);
            """
        );
        await using (
            var insert = new SqlCommand(
                "INSERT INTO #l VALUES (1, @late), (1, @early), (1, NULL), (2, NULL)",
                connection
            )
        )
        {
            insert.Parameters.AddWithValue("@late", Late);
            insert.Parameters.AddWithValue("@early", Early);
            await insert.ExecuteNonQueryAsync();
        }

        await Run(connection, OrderMarkAndDuplicates.CarryPieceMarksSql("#o", "#l"));

        var marks = new Dictionary<int, DateTimeOffset?>();
        await using (var select = new SqlCommand("SELECT Id, MarkedUpdatedAt FROM #o", connection))
        await using (var reader = await select.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                marks[reader.GetInt32(0)] = reader.IsDBNull(1) ? null : reader.GetDateTimeOffset(1);

        Assert.Equal(Early, marks[1]);
        Assert.Null(marks[2]);
    }

    /// <summary>
    /// ikas's own status is filled on the web orders already stored: until now only the sync set a web order's status, so
    /// it is ikas's — an order ikas cancelled before the column came is not "still to cancel in ikas". A WhatsApp order
    /// has no ikas status and stays null.
    /// </summary>
    [RequiresDockerFact]
    public async Task ChannelStatus_IsFilledFromTheWebOrdersStatus()
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        await Run(
            connection,
            """
            CREATE TABLE #o (Id int NOT NULL, ExternalOrderId nvarchar(64) NULL, Status int NOT NULL, ChannelStatus int NULL);
            INSERT INTO #o (Id, ExternalOrderId, Status) VALUES (1, N'ikas-1', 4), (2, N'ikas-2', 1), (3, NULL, 4);
            """
        );

        await Run(connection, OrderMarkAndDuplicates.ChannelStatusFromStatusSql("#o"));

        var statuses = new Dictionary<int, int?>();
        await using (var select = new SqlCommand("SELECT Id, ChannelStatus FROM #o", connection))
        await using (var reader = await select.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                statuses[reader.GetInt32(0)] = reader.IsDBNull(1) ? null : reader.GetInt32(1);

        Assert.Equal(
            new Dictionary<int, int?>
            {
                [1] = 4,
                [2] = 1,
                [3] = null,
            },
            statuses
        );
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
