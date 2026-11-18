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
    /// <summary>The one character the fold refuses: no piece holding it is ever saved.</summary>
    private const char Refused = (char)0xFFFE;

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
    /// Every character of the Basic Multilingual Plane, on a piece of its own several ways: alone, glued to a letter,
    /// between two letters and twice beside another letter. And every one that decomposes, decomposed, the same ways and
    /// between apostrophes. The key the migration writes is the app's every time, though the app composes the writing
    /// first and the SQL reads it as it is.
    /// </summary>
    [RequiresDockerFact]
    public async Task Every_character_is_read_as_the_app_reads_it()
    {
        var written = new List<string>();
        for (var code = 0; code <= char.MaxValue; code++)
        {
            var c = (char)code;
            if (char.IsSurrogate(c) || c == Refused)
                continue;
            var one = c.ToString();
            written.AddRange([one, "A" + one, "x" + one + "y", $"{one} z,{one}"]);

            var decomposed = one.Normalize(NormalizationForm.FormD);
            if (decomposed != one)
                written.AddRange([decomposed, "A" + decomposed + "B", " " + decomposed + " ", "'" + decomposed + "'"]);
        }

        var wrong = await WrongKeysAsync(written);

        Assert.Empty(wrong);
        Assert.True(written.Count > 4 * (char.MaxValue + 1 - 2048 - 1), $"{written.Count} pieces");
    }

    /// <summary>
    /// Pieces written every way, drawn at random: letters of the whole plane, composed and decomposed, among words,
    /// numbers, marks no letter composes with, apostrophes, quotes, emoji and characters beyond the plane, between every
    /// kind of separator and none: sorted and counted as the app does.
    /// </summary>
    [RequiresDockerFact]
    public async Task Pieces_written_every_way_are_read_as_the_app_reads_them()
    {
        var random = new Random(71);
        var plane = Enumerable
            .Range(0, char.MaxValue + 1)
            .Select(code => (char)code)
            .Where(c => !char.IsSurrogate(c) && c != Refused)
            .ToArray();
        var letters = plane.Where(c => OrderSearchText.LetterKeyOf(c.ToString()).Length == 1).ToArray();
        var separators = plane.Where(OrderSearchText.SeparatesLetters).ToArray();
        var marks = plane
            .Where(c =>
                System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                    is System.Globalization.UnicodeCategory.NonSpacingMark
                        or System.Globalization.UnicodeCategory.SpacingCombiningMark
                        or System.Globalization.UnicodeCategory.EnclosingMark
            )
            .ToArray();
        string[] around = ["\"", "(", ")", "'", "\u2019", "\u2018", "🧿", "!", "&", "_"];
        string[] beyond = ["🧿", "💕", char.ConvertFromUtf32(0x2F800), char.ConvertFromUtf32(0x1D400), "\uFA6C"];

        var written = new List<string>();
        for (var piece = 0; piece < 20_000; piece++)
        {
            var text = new StringBuilder();
            for (var part = random.Next(1, 13); part > 0; part--)
            {
                var next = random.Next(12) switch
                {
                    < 4 => Wrapped(letters[random.Next(letters.Length)].ToString()),
                    4 => letters[random.Next(letters.Length)].ToString().Normalize(NormalizationForm.FormD),
                    < 7 => new string([
                        .. Enumerable.Range(0, random.Next(2, 7)).Select(_ => letters[random.Next(letters.Length)]),
                    ]),
                    7 => random.Next(0, 100).ToString(),
                    8 => plane[random.Next(plane.Length)].ToString(),
                    9 => beyond[random.Next(beyond.Length)],
                    10 => letters[random.Next(letters.Length)] + marks[random.Next(marks.Length)].ToString(),
                    _ => "",
                };
                var separator = new string([
                    .. Enumerable.Range(0, random.Next(0, 3)).Select(_ => separators[random.Next(separators.Length)]),
                ]);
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

    /// <summary>The ways customers wrote their letters, Turkish letters, apostrophes and the plane's edge among them.</summary>
    [RequiresDockerTheory]
    [InlineData("İ+R+E+M+SONSUZ+BOŞ KALP")]
    [InlineData("Y büyük E S küçük")]
    [InlineData("M büyük B-A küçük")]
    [InlineData("E büyük,h m kucuk")]
    [InlineData("T ve K harfi 9 nazar boncuğu 10 küçük kalp")]
    [InlineData("A+A+B")]
    [InlineData("İ I ı i Ş Ç Ğ Ü Ö")]
    [InlineData("I\u0307 S\u0327")]
    [InlineData("M.E.M.Ç")]
    [InlineData("\"S\" (H) \u2018E D)")]
    [InlineData("A🧿B 💕 \uFA6C C")]
    [InlineData("O&İ M(8)Y+28/09/2026 S+H(KALPLİ")]
    [InlineData("BNİDA (B'Sİ TAŞLI SADECE) taç E\u2019nin 'S'")]
    [InlineData("ax\u0302b x\u0302")]
    [InlineData("a\u0009b\u000Ac\u00A0d\u3000e")]
    [InlineData("")]
    public async Task A_piece_is_read_as_the_app_reads_it(string written)
    {
        Assert.Empty(await WrongKeysAsync([written]));
    }

    /// <summary>Writing that arrives decomposed reads as composed, on both sides.</summary>
    [RequiresDockerTheory]
    [InlineData("Y büyük E S küçük", "esy")]
    [InlineData("küçük İREM", "")]
    [InlineData("Ş+İ+Ö", "ios")]
    public async Task Decomposed_writing_is_read_as_the_app_reads_it(string written, string key)
    {
        var decomposed = written.Normalize(NormalizationForm.FormD);

        Assert.Equal(key, OrderSearchText.LetterKeyOf(decomposed));
        Assert.Empty(await WrongKeysAsync([decomposed]));
    }

    /// <summary>
    /// The walk reaches the column's end: a charm at the last place the longest writing holds is read, as the app reads
    /// it. A walk cut short of the column would leave it out.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData(499)]
    [InlineData(TrackedOrderLine.PersonalizationMaxLength)]
    public async Task A_charm_at_the_end_of_the_longest_writing_is_read(int length)
    {
        var written = new string('k', length - 2) + " Z";

        Assert.Equal("z", OrderSearchText.LetterKeyOf(written));
        Assert.Empty(await WrongKeysAsync([written]));
    }

    /// <summary>
    /// The pieces of a tenant entered through the app: the key the migration writes for each is the one the app wrote,
    /// Turkish letters, decomposed writing and apostrophes included, and a piece with nothing written keeps "".
    /// </summary>
    [RequiresDockerFact]
    public async Task The_pieces_of_a_seeded_tenant_get_the_keys_the_app_wrote()
    {
        var tenant = FakeCurrentUser.ATenant();
        string?[] written =
        [
            "İ+R+E+M+SONSUZ+BOŞ KALP",
            "Y büyük E S küçük",
            "Y büyük E S küçük".Normalize(NormalizationForm.FormD),
            "M büyük B-A küçük",
            "E büyük,h m kucuk",
            "T ve K harfi 9 nazar boncuğu 10 küçük kalp",
            "Z Z (HER İKİSİDE Z HARFİ)",
            "Ş+Ç+Ğ+Ü+Ö+İ+I+ı",
            "Büyük harf: D , küçük harf: s",
            "BNİDA (B'Sİ TAŞLI SADECE)",
            "M(8)Y+28/09/2026",
            "O&İ",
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
        Assert.Equal(2, keys.Count(k => k.App == "esy"));
        Assert.Contains(("cgiiiosu", "cgiiiosu"), keys);
        Assert.Contains(("my", "my"), keys);
        Assert.Contains(("io", "io"), keys);
        Assert.Contains(("", ""), keys);
    }

    /// <summary>
    /// The map fits the SQL it is written into: no character of a class is one LIKE reads as its own, the lists fit their
    /// variables, and the script is ASCII, so no editor or encoding can change what it holds. It holds no list of
    /// separators: a part is what the classes name.
    /// </summary>
    [Fact]
    public void The_map_fits_its_SQL()
    {
        var map = PieceLetterKeys.Map;

        Assert.All("[]^%_-", c => Assert.True(OrderSearchText.SeparatesLetters(c), $"'{c}' parts the letters"));
        Assert.Equal(map.From.Length, map.To.Length);
        Assert.All(
            new[] { map.Part, map.Kept, map.NotALetter, map.From },
            list => Assert.InRange(list.Length, 1, 3_990)
        );
        Assert.All(PieceLetterKeys.FillKeysSql("[TrackedOrderLines]"), c => Assert.InRange(c, '\u0000', '\u007F'));
        Assert.Contains("İ", map.From);
        Assert.Contains("'", map.Part);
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
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 600 };
        await command.ExecuteNonQueryAsync();
    }
}
