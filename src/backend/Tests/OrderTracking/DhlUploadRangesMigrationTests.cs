using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The parcels already kept get the search key the app gives a new one (<see cref="DhlParcel.SearchKeyOf"/>), written by
/// the migration's own fold. The fixture's database is built from the current model, past the migration, so its step runs
/// here on a temp table of the old shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class DhlUploadRangesMigrationTests(SqlServerFixture fixture)
{
    [RequiresDockerTheory]
    [InlineData("HANDE KARACA", "GAZİANTEP")]
    [InlineData("SEDA IŞIKÇI", "KONYA")]
    [InlineData("şükrü öğüt", "Afyonkarahisar")]
    [InlineData("ALİ VELİ-O'NEIL", "İÇEL")]
    public async Task AParcelsKey_IsFoldedAsTheAppFoldsIt(string name, string city)
    {
        await using var connection = await OldShapeAsync((name, city));

        await Run(connection, DhlUploadRanges.GuardFoldableSql("#parcels"));
        await Run(connection, DhlUploadRanges.FillSearchKeysSql("#parcels"));

        await using var read = new SqlCommand("SELECT SearchKey FROM #parcels", connection);
        Assert.Equal(DhlParcel.SearchKeyOf(name, city), await read.ExecuteScalarAsync() as string);
    }

    /// <summary>
    /// A recipient holding a letter the fold turns into more than one stops the migration before any key is kept, and the
    /// message names the parcel by its tenant and id.
    /// </summary>
    [RequiresDockerFact]
    public async Task ARecipientTheMapCannotFold_StopsTheMigration()
    {
        await using var connection = await OldShapeAsync(("AYŞE YILMAZ", "VAN"), ("김민수", "VAN"));

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, DhlUploadRanges.GuardFoldableSql("#parcels"))
        );

        Assert.Contains("DhlUploadRanges: 1 DHL parcels", stopped.Message);
        Assert.Contains("tenant 6 #2", stopped.Message);
    }

    /// <summary>The parcels as the migration finds them, each of tenant 6: names under PROD's collation, no key yet.</summary>
    private async Task<SqlConnection> OldShapeAsync(params (string Name, string City)[] parcels)
    {
        // A temp table lives with its connection: everything a test does runs on this one.
        var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        var rows = string.Join(", ", parcels.Select((p, i) => $"({i + 1}, 6, {Literal(p.Name)}, {Literal(p.City)})"));
        await Run(
            connection,
            $"""
            CREATE TABLE #parcels (
                Id int NOT NULL PRIMARY KEY,
                TenantId int NOT NULL,
                RecipientName nvarchar(200) COLLATE Turkish_CI_AS NOT NULL,
                City nvarchar(100) COLLATE Turkish_CI_AS NOT NULL,
                SearchKey nvarchar(301) COLLATE Latin1_General_100_BIN2 NULL);
            INSERT INTO #parcels (Id, TenantId, RecipientName, City) VALUES {rows};
            """
        );
        return connection;
    }

    /// <summary>Text as an N'' literal built from its code units, so no character is read as SQL.</summary>
    private static string Literal(string text) => string.Join(" + ", text.Select(c => $"NCHAR({(int)c})"));

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
