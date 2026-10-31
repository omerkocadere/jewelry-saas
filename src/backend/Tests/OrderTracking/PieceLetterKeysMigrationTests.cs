using System.Data;
using System.Text;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Infrastructure.Data.Migrations;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The pieces already taken get the letter key the app would give them (<see cref="OrderSearchText.LetterKeyOf"/>): the
/// migration's SQL is generated from the rule, and read here against it. The fixture's database is created from the
/// current model, already past the migration, so its step runs here on a temp table of the old shape.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class PieceLetterKeysMigrationTests(SqlServerFixture fixture)
{
    /// <summary>The pieces as the migration finds them: the writing under PROD's collation, the key just added.</summary>
    private async Task<SqlConnection> OldShapeAsync()
    {
        // A temp table lives with its connection: everything a test does runs on this one.
        var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            """
            CREATE TABLE #lines (
                Id int NOT NULL PRIMARY KEY,
                Personalization nvarchar(500) COLLATE Turkish_CI_AS NULL,
                LetterKey nvarchar(250) COLLATE Latin1_General_100_BIN2 NOT NULL DEFAULT N'');
            """
        );
        return connection;
    }

    /// <summary>
    /// Every character of the Basic Multilingual Plane, on a piece of its own three ways — alone, glued to a letter, and
    /// twice beside another letter: the key the migration writes is the app's, every time.
    /// </summary>
    [RequiresDockerFact]
    public async Task Every_character_is_read_as_the_app_reads_it()
    {
        var written = new List<string>();
        for (var code = 0; code <= char.MaxValue; code++)
        {
            var c = (char)code;
            if (char.IsSurrogate(c) || c == '￾')
                continue;
            written.Add(c.ToString());
            written.Add("A" + c);
            written.Add($"{c} z,{c}");
        }

        var wrong = await WrongKeysAsync(written);

        Assert.Empty(wrong);
        Assert.Equal((char.MaxValue + 1 - 2048 - 1) * 3, written.Count);
    }

    /// <summary>
    /// Pieces written every way, drawn at random: letters of the whole plane among words, numbers, marks, quotes,
    /// emoji and characters beyond the plane, between every separator and none — sorted and counted as the app does.
    /// </summary>
    [RequiresDockerFact]
    public async Task Pieces_written_every_way_are_read_as_the_app_reads_them()
    {
        var random = new Random(18);
        var letters = Enumerable
            .Range(0, char.MaxValue + 1)
            .Select(code => (char)code)
            .Where(c => !char.IsSurrogate(c) && c != '￾' && OrderSearchText.LetterKeyOf(c.ToString()).Length == 1)
            .ToArray();
        string[] around = ["\"", "(", ")", "‘", "'", "🧿", "̇", "́", "❤️", "!"];
        string[] beyond = ["🧿", "💕", "\U0002F800", "\U0001D400", "\U0001D15E"];
        var separators = PieceLetterKeys.Map.Separators + "&&__";

        var written = new List<string>();
        for (var piece = 0; piece < 20_000; piece++)
        {
            var text = new StringBuilder();
            for (var part = random.Next(1, 13); part > 0; part--)
            {
                var next = random.Next(10) switch
                {
                    < 4 => Wrapped(letters[random.Next(letters.Length)].ToString()),
                    < 6 => new string([
                        .. Enumerable.Range(0, random.Next(2, 7)).Select(_ => letters[random.Next(letters.Length)]),
                    ]),
                    6 => random.Next(0, 100).ToString(),
                    7 => ((char)random.Next(0, 0xD800)).ToString(),
                    8 => beyond[random.Next(beyond.Length)],
                    _ => "",
                };
                var separator = string.Concat(
                    Enumerable.Range(0, random.Next(0, 3)).Select(_ => separators[random.Next(separators.Length)])
                );
                if (text.Length + next.Length + separator.Length > TrackedOrderLine.PersonalizationMaxLength)
                    break;
                text.Append(next).Append(separator);
            }
            written.Add(text.ToString());
        }

        var wrong = await WrongKeysAsync(written);

        Assert.Empty(wrong);

        string Wrapped(string letter) =>
            random.Next(3) switch
            {
                0 => letter,
                1 => around[random.Next(around.Length)] + letter,
                _ => letter + around[random.Next(around.Length)],
            };
    }

    /// <summary>The ways customers wrote their letters, Turkish letters and the plane's edge among them.</summary>
    [RequiresDockerTheory]
    [InlineData("İ+R+E+M+SONSUZ+BOŞ KALP")]
    [InlineData("Y büyük E S küçük")]
    [InlineData("M büyük B-A küçük")]
    [InlineData("E büyük,h m kucuk")]
    [InlineData("T ve K harfi 9 nazar boncuğu 10 küçük kalp")]
    [InlineData("A+A+B")]
    [InlineData("İ I ı i Ş Ç Ğ Ü Ö")]
    [InlineData("İ Ş")]
    [InlineData("M.E.M.Ç")]
    [InlineData("\"S\" (H) ‘E D)")]
    [InlineData("A🧿 💕 \U0002F800 B")]
    [InlineData("O&İ")]
    [InlineData("a\tb\nc d　e")]
    [InlineData("")]
    public async Task A_piece_is_read_as_the_app_reads_it(string written)
    {
        Assert.Empty(await WrongKeysAsync([written]));
    }

    /// <summary>
    /// The pieces of a tenant entered through the app: the key the migration writes for each is the one the app wrote,
    /// Turkish letters included, and a piece with nothing written keeps "".
    /// </summary>
    [RequiresDockerFact]
    public async Task The_pieces_of_a_seeded_tenant_get_the_keys_the_app_wrote()
    {
        var tenant = FakeCurrentUser.ATenant();
        string?[] written =
        [
            "İ+R+E+M+SONSUZ+BOŞ KALP",
            "Y büyük E S küçük",
            "M büyük B-A küçük",
            "E büyük,h m kucuk",
            "T ve K harfi 9 nazar boncuğu 10 küçük kalp",
            "Z Z (HER İKİSİDE Z HARFİ)",
            "Ş+Ç+Ğ+Ü+Ö+İ+I+ı",
            "Büyük harf: D , küçük harf: s",
            "ŞEYMA",
            null,
        ];
        await using (var db = fixture.CreateContext(tenant))
        {
            db.TrackedOrders.AddRange(written.Select((text, i) => Order(i + 1, text)));
            await db.SaveChangesAsync();
        }

        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(
            connection,
            $"""
            SELECT Id, Personalization, CONVERT(nvarchar(250), N'') COLLATE Latin1_General_100_BIN2 AS LetterKey
            INTO #lines FROM TrackedOrderLines WHERE TenantId = {tenant.TenantId};
            """
        );
        await Run(connection, PieceLetterKeys.FillKeysSql("#lines"));
        var keys = await PairsAsync(
            connection,
            $"""
            SELECT l.LetterKey, m.LetterKey FROM TrackedOrderLines l JOIN #lines m ON m.Id = l.Id
            WHERE l.TenantId = {tenant.TenantId}
            """
        );

        Assert.Equal(written.Length, keys.Count);
        Assert.All(keys, k => Assert.Equal(k.App, k.Migration));
        Assert.Contains(("eimr", "eimr"), keys);
        Assert.Contains(("cgiiiosu", "cgiiiosu"), keys);
        Assert.Contains(("", ""), keys);
    }

    /// <summary>
    /// The map fits the SQL it is written into: no character of a class is one LIKE reads as its own, the lists fit their
    /// variables, and the script is ASCII, so no editor or encoding can change what it holds.
    /// </summary>
    [Fact]
    public void The_map_fits_its_SQL()
    {
        var map = PieceLetterKeys.Map;

        Assert.All("[]^%_-", c => Assert.Equal("", OrderSearchText.Compact(c.ToString())));
        Assert.Equal(map.From.Length, map.To.Length);
        Assert.All(
            new[] { map.Separators, map.Kept, map.NotALetter, map.From },
            list => Assert.InRange(list.Length, 1, 3_990)
        );
        Assert.All(PieceLetterKeys.FillKeysSql("[TrackedOrderLines]"), c => Assert.InRange(c, '\0', '\x7F'));
        Assert.Contains("İ", map.From);
    }

    /// <summary>The pieces whose key the migration writes otherwise than the app: what was written, and both keys.</summary>
    private async Task<List<string>> WrongKeysAsync(IReadOnlyList<string> written)
    {
        await using var connection = await OldShapeAsync();
        var rows = new DataTable();
        rows.Columns.Add("Id", typeof(int));
        rows.Columns.Add("Personalization", typeof(string));
        rows.Columns.Add("LetterKey", typeof(string));
        for (var id = 0; id < written.Count; id++)
            rows.Rows.Add(id, written[id].Length == 0 ? DBNull.Value : written[id], "");
        using (
            var bulk = new SqlBulkCopy(connection)
            {
                DestinationTableName = "#lines",
                BatchSize = 10_000,
                BulkCopyTimeout = 0,
            }
        )
            await bulk.WriteToServerAsync(rows);

        await Run(connection, PieceLetterKeys.FillKeysSql("#lines"));

        var keys = new Dictionary<int, string>();
        await using (var read = new SqlCommand("SELECT Id, LetterKey FROM #lines", connection))
        await using (var reader = await read.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                keys[reader.GetInt32(0)] = reader.GetString(1);

        return
        [
            .. written
                .Select((text, id) => (Text: text, App: OrderSearchText.LetterKeyOf(text), Migration: keys[id]))
                .Where(r => r.App != r.Migration)
                .Take(50)
                .Select(r => $"{Codes(r.Text)}: app {Codes(r.App)}, migration {Codes(r.Migration)}"),
        ];
    }

    private static TrackedOrder Order(int number, string? written) =>
        TrackedOrder
            .Enter(
                number,
                new DateTimeOffset(2026, 10, 31, 9, 0, 0, TimeSpan.Zero),
                new OrderCustomer("Emel Acemi", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, null, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Aile Kolyesi", null, 1, 1000m, new LineAttributes(written))],
                1,
                new DateTimeOffset(2026, 10, 31, 9, 0, 0, TimeSpan.Zero)
            )
            .Value;

    private static string Codes(string text) => "[" + string.Join(" ", text.Select(c => ((int)c).ToString("X4"))) + "]";

    private static async Task<List<(string App, string Migration)>> PairsAsync(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var pairs = new List<(string, string)>();
        while (await reader.ReadAsync())
            pairs.Add((reader.GetString(0), reader.GetString(1)));
        return pairs;
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 300 };
        await command.ExecuteNonQueryAsync();
    }
}
