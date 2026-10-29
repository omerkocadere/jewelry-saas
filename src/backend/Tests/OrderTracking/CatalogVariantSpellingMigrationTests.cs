using System.Text.Json;
using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A catalogue read before its values were spelt one way left ikas's spelling in the row; the migration spells it once,
/// as the read now writes it. Run on a temp table of the catalogue's shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class CatalogVariantSpellingMigrationTests(SqlServerFixture fixture)
{
    /// <summary>
    /// "BÜYÜK  KALP" beside "BÜYÜK KALP" is one value where the first stood, a blank one is none, a tab and a no-break
    /// space read as spaces, a quote survives the rebuild, and a value longer than a piece's column is clipped to it;
    /// the variants keep their order, one of only blanks keeps its name and no value, and a product with none keeps none.
    /// A product already spelt is not written, though EF stored its letters escaped and the rebuild would not.
    /// </summary>
    [RequiresDockerFact]
    public async Task EveryValue_TakesItsOneSpelling_InItsOrder()
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            """
            CREATE TABLE #p (Id int NOT NULL, Variants nvarchar(max) NOT NULL);
            INSERT INTO #p VALUES
                (1, N'[{"Name":"1. CHARM","Values":["NAZAR","BÜYÜK  KALP","  ","BÜYÜK KALP","\tAY' + NCHAR(160) + N'"]},{"Name":"Zincir Uzunluğu","Values":["60  cm","Uzun \"özel\""]}]'),
                (2, N'[]'),
                (4, N'[{"Name":"Taş","Values":["  ",""]}]'),
                (5, N'[{"Name":"Fig\u00FCr","Values":["Ta\u00E7","Ay"]}]'),
                (3, N'[{"Name":"Not","Values":["' + REPLICATE(CAST(N'a' AS nvarchar(max)), 250) + N'"]}]');
            """
        );

        await Run(connection, CatalogVariantSpelling.SpellVariantsSql("#p"));

        await using (var untouched = new SqlCommand("SELECT Variants FROM #p WHERE Id = 5", connection))
            Assert.Equal(
                """[{"Name":"Fig\u00FCr","Values":["Ta\u00E7","Ay"]}]""",
                (string?)await untouched.ExecuteScalarAsync()
            );

        var products = new Dictionary<int, List<Variant>>();
        await using (var select = new SqlCommand("SELECT Id, Variants FROM #p", connection))
        await using (var reader = await select.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                products[reader.GetInt32(0)] = JsonSerializer.Deserialize<List<Variant>>(reader.GetString(1))!;

        Assert.Equal(["1. CHARM", "Zincir Uzunluğu"], products[1].Select(v => v.Name));
        Assert.Equal(["NAZAR", "BÜYÜK KALP", "AY"], products[1][0].Values);
        Assert.Equal(["60 cm", "Uzun \"özel\""], products[1][1].Values);
        Assert.Empty(products[2]);
        Assert.Empty(Assert.Single(products[4]).Values);
        Assert.Equal(new string('a', 200), Assert.Single(Assert.Single(products[3]).Values));
    }

    private sealed record Variant(string Name, List<string> Values);

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
