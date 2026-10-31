using System.Data;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// The keys of the cards and tags already there are folded as the app folds a name, or the migration stops before any
/// is kept. The fixture's database is created from the current model, already past the migration, so its steps are
/// run here on temp tables of the old shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TurkishNameKeysMigrationTests(SqlServerFixture fixture)
{
    /// <summary>The cards and tags as the migration finds them: names under PROD's collation, keys not yet written.</summary>
    private async Task<SqlConnection> OldShapeAsync()
    {
        // A temp table lives with its connection: everything a test does runs on this one.
        var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            """
            CREATE TABLE #cards (
                Id int NOT NULL PRIMARY KEY,
                TenantId int NOT NULL,
                FullName nvarchar(200) COLLATE Turkish_CI_AS NOT NULL,
                NameSearchKey nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL);
            CREATE TABLE #tags (
                Id int NOT NULL PRIMARY KEY,
                TenantId int NOT NULL,
                Name nvarchar(50) COLLATE Turkish_CI_AS NOT NULL,
                NameKey nvarchar(50) COLLATE Latin1_General_100_BIN2 NULL,
                IsDeleted bit NOT NULL);
            """
        );
        return connection;
    }

    /// <summary>
    /// Every character of the Basic Multilingual Plane, a card's name of its own: the key the migration writes is the
    /// app's fold of it, or the guard holds it back. None is both: a character the guard lets through is folded.
    /// </summary>
    [RequiresDockerFact]
    public async Task Every_character_is_folded_as_the_app_folds_it_or_held_back()
    {
        await using var connection = await OldShapeAsync();
        var names = new DataTable();
        names.Columns.Add("Id", typeof(int));
        names.Columns.Add("TenantId", typeof(int));
        names.Columns.Add("FullName", typeof(string));
        names.Columns.Add("NameSearchKey", typeof(string));
        for (var code = 0; code <= char.MaxValue; code++)
        {
            if (!char.IsSurrogate((char)code))
                names.Rows.Add(code, 6, ((char)code).ToString(), null);
        }
        await BulkAsync(connection, "#cards", names);

        await Run(connection, TurkishNameKeys.FillKeysSql("#cards", "#tags"));
        var keys = await ReadAsync(
            connection,
            $"SELECT Id, NameSearchKey, CASE WHEN {TurkishNameKeys.UnfoldableSql("FullName")} THEN 1 ELSE 0 END FROM #cards"
        );

        var wrong = new List<string>();
        foreach (var (code, key, heldBack) in keys)
        {
            var c = ((char)code).ToString();
            string? folded;
            try
            {
                folded = c.FoldDiacritics();
            }
            catch (ArgumentException)
            {
                folded = null;
            }

            var foldable = folded is { Length: <= 1 };
            if (heldBack == foldable || (foldable && key != folded))
                wrong.Add($"U+{code:X4}: key {Codes(key)}, app {Codes(folded)}, held back {heldBack}");
        }

        Assert.Empty(wrong);
        Assert.Equal(char.MaxValue + 1 - 2048, keys.Count);
    }

    /// <summary>
    /// A whole name is its letters folded one by one: Turkish in capitals and small letters, a mark typed apart from its
    /// letter, punctuation, and a sign beyond the plane, which the fold keeps.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData("Ahmet Yılmaz")]
    [InlineData("AHMET YILMAZ")]
    [InlineData("İREM ÖZTÜRK-ÇAĞLAYAN")]
    [InlineData("Şükrü İşık")]
    [InlineData("Hâle O'Neil & Co.")]
    [InlineData("💎 VIP ❤️")]
    public async Task A_name_is_folded_as_the_app_folds_it(string name)
    {
        await using var connection = await OldShapeAsync();
        await Run(connection, $"INSERT INTO #cards (Id, TenantId, FullName) VALUES (1, 6, {Literal(name)})");
        await Run(
            connection,
            $"INSERT INTO #tags (Id, TenantId, Name, IsDeleted) VALUES (1, 6, {Literal(name[..Math.Min(name.Length, 50)])}, 0)"
        );

        await Run(connection, TurkishNameKeys.GuardFoldableSql("#cards", "FullName"));
        await Run(connection, TurkishNameKeys.FillKeysSql("#cards", "#tags"));

        Assert.Equal(name.FoldDiacritics(), await ScalarAsync(connection, "SELECT NameSearchKey FROM #cards"));
        Assert.Equal(
            name[..Math.Min(name.Length, 50)].FoldDiacritics(),
            await ScalarAsync(connection, "SELECT NameKey FROM #tags")
        );
    }

    /// <summary>
    /// A name holding a letter the fold turns into more than one — a Hangul syllable, a musical sign beyond the plane —
    /// stops the migration, and the message names the table, the column, and the row by its tenant and id: the site is
    /// offline, and nobody types the class of letters the guard looked for.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData("김민수")]
    [InlineData("Ahmet \U0001D15E")]
    public async Task A_name_the_map_cannot_fold_stops_the_migration(string name)
    {
        await using var connection = await OldShapeAsync();
        await Run(
            connection,
            $"INSERT INTO #cards (Id, TenantId, FullName) VALUES (1, 6, N'Ahmet Yılmaz'), (2, 9, {Literal(name)})"
        );

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TurkishNameKeys.GuardFoldableSql("#cards", "FullName"))
        );

        Assert.Equal(50000, stopped.Number);
        Assert.Equal(
            "TurkishNameKeys: 1 rows of #cards hold a letter in FullName that folds into more than one, such as a "
                + "Hangul syllable (tenant 9: 2); no key is kept.",
            stopped.Message
        );
    }

    /// <summary>
    /// Many such rows: the first twenty by tenant and id are named, grouped by tenant, and the rest counted, so the
    /// message stays whole.
    /// </summary>
    [RequiresDockerFact]
    public async Task The_guard_names_its_first_rows_and_counts_the_rest()
    {
        await using var connection = await OldShapeAsync();
        var rows = Enumerable.Range(1, 25).Select(id => $"({id}, {(id <= 15 ? 6 : 9)}, N'김민수')");
        await Run(connection, $"INSERT INTO #cards (Id, TenantId, FullName) VALUES {string.Join(", ", rows)}");

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TurkishNameKeys.GuardFoldableSql("#cards", "FullName"))
        );

        Assert.Equal(
            "TurkishNameKeys: 25 rows of #cards hold a letter in FullName that folds into more than one, such as a "
                + "Hangul syllable (tenant 6: 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15; tenant 9: 16, 17, 18, "
                + "19, 20; 5 more); no key is kept.",
            stopped.Message
        );
    }

    /// <summary>
    /// At its longest — the first twenty rows each of a tenant of its own, every number as long as an int's — the message
    /// is still within the 2,047 characters SQL Server sends whole.
    /// </summary>
    [RequiresDockerFact]
    public async Task The_guards_message_fits_whole()
    {
        await using var connection = await OldShapeAsync();
        var rows = Enumerable.Range(0, 30).Select(i => $"({int.MaxValue - i}, {int.MaxValue - i}, N'김민수')");
        await Run(connection, $"INSERT INTO #cards (Id, TenantId, FullName) VALUES {string.Join(", ", rows)}");

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TurkishNameKeys.GuardFoldableSql("#cards", "FullName"))
        );

        Assert.EndsWith("; 10 more); no key is kept.", stopped.Message);
        Assert.Equal(TurkishNameKeys.ListedRows, stopped.Message.Split("tenant ").Length - 1);
        Assert.True(stopped.Message.Length <= 2047, $"{stopped.Message.Length} characters");
    }

    /// <summary>
    /// Every letter beyond the plane that the fold changes is held back: SQL Server reads it as two halves, which no
    /// map of one character can write.
    /// </summary>
    [RequiresDockerFact]
    public async Task Every_letter_beyond_the_plane_the_fold_changes_is_held_back()
    {
        await using var connection = await OldShapeAsync();
        var changed = Enumerable
            .Range(0x10000, 0x100000)
            .Select(char.ConvertFromUtf32)
            .Where(letter =>
            {
                try
                {
                    return letter.FoldDiacritics() != letter;
                }
                catch (ArgumentException)
                {
                    return true;
                }
            })
            .ToList();
        var names = new DataTable();
        names.Columns.Add("Id", typeof(int));
        names.Columns.Add("TenantId", typeof(int));
        names.Columns.Add("FullName", typeof(string));
        names.Columns.Add("NameSearchKey", typeof(string));
        foreach (var (letter, id) in changed.Select((letter, id) => (letter, id)))
            names.Rows.Add(id, 6, letter, null);
        await BulkAsync(connection, "#cards", names);

        var free = await ScalarAsync(
            connection,
            $"SELECT CONVERT(nvarchar(20), COUNT(*)) FROM #cards WHERE NOT ({TurkishNameKeys.UnfoldableSql("FullName")})"
        );

        Assert.NotEmpty(changed);
        Assert.Equal("0", free);
    }

    /// <summary>
    /// Two live tags of a tenant that read as one stop the migration, named with their tenant, before the unique index
    /// would refuse them with no word of which. Another tenant's, or a deleted one, is no clash.
    /// </summary>
    [RequiresDockerFact]
    public async Task Two_live_tags_that_read_as_one_stop_the_migration()
    {
        await using var connection = await OldShapeAsync();
        await Run(
            connection,
            """
            INSERT INTO #tags (Id, TenantId, Name, IsDeleted) VALUES
                (1, 6, N'VIP', 0), (2, 6, N'vip', 0), (3, 9, N'VIP', 0), (4, 9, N'Vıp', 1),
                (5, 6, N'ışık', 0), (6, 6, N'ISIK', 0), (7, 6, N'Düzenli', 0);
            """
        );
        await Run(connection, TurkishNameKeys.FillKeysSql("#cards", "#tags"));

        var stopped = await Assert.ThrowsAsync<SqlException>(() =>
            Run(connection, TurkishNameKeys.GuardClashesSql("#tags"))
        );

        Assert.Equal(50000, stopped.Number);
        Assert.Equal(
            "TurkishNameKeys: live tags that read as one name (tenant 6: VIP, vip; tenant 6: ışık, ISIK); no key is kept.",
            Sorted(stopped.Message)
        );
    }

    /// <summary>Tags that read apart pass: one name in two tenants, and a deleted one beside a live one.</summary>
    [RequiresDockerFact]
    public async Task Tags_that_read_apart_pass()
    {
        await using var connection = await OldShapeAsync();
        await Run(
            connection,
            """
            INSERT INTO #tags (Id, TenantId, Name, IsDeleted) VALUES
                (1, 6, N'VIP', 0), (2, 9, N'vip', 0), (3, 6, N'Vıp', 1), (4, 6, N'Düzenli', 0);
            """
        );
        await Run(connection, TurkishNameKeys.FillKeysSql("#cards", "#tags"));

        Assert.Null(await Record.ExceptionAsync(() => Run(connection, TurkishNameKeys.GuardClashesSql("#tags"))));
    }

    /// <summary>The clashes in a fixed order: the server may list two groups either way round.</summary>
    private static string Sorted(string message)
    {
        const string head = "TurkishNameKeys: live tags that read as one name (";
        const string tail = "); no key is kept.";
        Assert.StartsWith(head, message);
        Assert.EndsWith(tail, message);
        var groups = message[head.Length..^tail.Length].Split("; ").Order(StringComparer.Ordinal);
        return head + string.Join("; ", groups) + tail;
    }

    private static string Codes(string? text) =>
        text is null ? "(refused)" : "[" + string.Join(" ", text.Select(c => ((int)c).ToString("X4"))) + "]";

    /// <summary>Text as an N'' literal built from its code units, so no character is read as SQL.</summary>
    private static string Literal(string text) =>
        string.Join(" + ", text.Select(c => $"NCHAR({(int)c})")) is { Length: > 0 } built ? built : "N''";

    private static async Task BulkAsync(SqlConnection connection, string table, DataTable rows)
    {
        using var bulk = new SqlBulkCopy(connection) { DestinationTableName = table, BatchSize = 10_000 };
        await bulk.WriteToServerAsync(rows);
    }

    private static async Task<List<(int Code, string? Key, bool HeldBack)>> ReadAsync(
        SqlConnection connection,
        string sql
    )
    {
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<(int, string?, bool)>();
        while (await reader.ReadAsync())
            rows.Add((reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetInt32(2) == 1));
        return rows;
    }

    private static async Task<string?> ScalarAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        return await command.ExecuteScalarAsync() as string;
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
