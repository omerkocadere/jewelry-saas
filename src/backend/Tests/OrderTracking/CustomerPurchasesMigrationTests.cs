using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A resend after a return became a purchase, and a customer's web orders count among their typed orders'. The fixture's
/// database is created from the current model, already past the migration, so its data step is run here on two temp
/// tables of the old shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CustomerPurchasesMigrationTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Day = new(2026, 10, 20, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Ayşe (tenant 1, key K1): a returned web order — the web shop's own count, 7, stays — a resend, a cancelled sale, a
    /// repair and an open sale, each counted by the day it was placed: the resend is the second purchase, the cancelled
    /// sale was the third when it came and moves no one, the repair is the purchase before it, the open sale is the
    /// third. Another tenant's customer holding the same key is counted on their own.
    /// </summary>
    [RequiresDockerFact]
    public async Task EveryTypedOrder_IsCountedAgain_WithTheCustomersWebOrdersAmongThePurchases()
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            """
            CREATE TABLE #c (Id int NOT NULL, TenantId int NOT NULL, [Key] nvarchar(100) NOT NULL);
            CREATE TABLE #o (
                Id int NOT NULL, TenantId int NOT NULL, CustomerId int NULL, CustomerKey nvarchar(100) NOT NULL,
                Channel int NOT NULL, Kind int NOT NULL, Status int NOT NULL,
                OrderedAt datetimeoffset NOT NULL, CustomerOrderCount int NOT NULL);
            INSERT INTO #c VALUES (1, 1, N'K1'), (2, 2, N'K1');
            """
        );
        await using (
            var insert = new SqlCommand(
                """
                INSERT INTO #o VALUES
                    (1, 1, NULL, N'K1', 2, 1, 5, @d1, 7),
                    (2, 1, 1,    N'K1', 1, 2, 1, @d2, 1),
                    (3, 1, 1,    N'K1', 1, 1, 4, @d3, 99),
                    (4, 1, 1,    N'K1', 1, 3, 3, @d4, 99),
                    (5, 1, 1,    N'K1', 1, 1, 1, @d5, 99),
                    (6, 1, NULL, N'K2', 2, 1, 1, @d1, 4),
                    (7, 2, 2,    N'K1', 1, 1, 1, @d1, 99)
                """,
                connection
            )
        )
        {
            for (var i = 1; i <= 5; i++)
                insert.Parameters.AddWithValue("@d" + i, Day.AddDays(i));
            await insert.ExecuteNonQueryAsync();
        }

        await Run(connection, RecountCustomerPurchases.RecountSql("#o", "#c"));

        var counts = new Dictionary<int, int>();
        await using (var select = new SqlCommand("SELECT Id, CustomerOrderCount FROM #o", connection))
        await using (var reader = await select.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                counts[reader.GetInt32(0)] = reader.GetInt32(1);

        Assert.Equal(
            new Dictionary<int, int>
            {
                [1] = 7,
                [2] = 2,
                [3] = 3,
                [4] = 2,
                [5] = 3,
                [6] = 4,
                [7] = 1,
            },
            counts
        );
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
