using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// A Turkish name is found and named as a user reads it: a card gets its name folded for the search box
    /// (<c>Counterparty.NameSearchKey</c>), and a tag its name folded for the key the tenant's live tags are unique by
    /// (<c>CounterpartyTag.NameKey</c>) — both <c>TextFolding.FoldDiacritics</c>. The rows already there are folded
    /// here, by a map built from that fold; a count stops the migration before any key is kept if a name holds a letter
    /// the map cannot fold, or if two live tags of a tenant would read as one.
    /// </summary>
    /// <remarks>
    /// <para>The name index carries the card's key, so a search reads the tenant's names there and looks up only the
    /// cards that match, as it did when it read the name. The tags' unique index moves from the name, compared under
    /// the Turkish collation ("vip" is "VİP" there, not "VIP"), to the key, keeping its filter.</para>
    /// <para>The map is SQL Server's <c>TRANSLATE</c>, one character for one: every character of the Basic
    /// Multilingual Plane whose fold is one other character is listed with it, and each one the fold drops (a mark
    /// written apart from its letter) goes to a combining grave that is then removed. Ten thousand Hangul syllables and
    /// a few dozen other characters fold into two or three; no name holding one is folded here (see
    /// <see cref="GuardFoldableSql"/>). <c>TurkishNameKeysMigrationTests</c> runs every character through both.</para>
    /// </remarks>
    public partial class TurkishNameKeys : Migration
    {
        /// <summary>Where the map sends a character the fold drops; removed after the map, as the fold removes it.</summary>
        internal const char Dropped = '̀';

        /// <summary>The fold, character by character: what <c>TRANSLATE</c> can do, and what it cannot.</summary>
        internal static readonly FoldMap Map = FoldMap.Build();

        /// <summary>How many rows the message of <see cref="GuardFoldableSql"/> names; it counts the rest.</summary>
        internal const int ListedRows = 20;

        /// <summary>
        /// No name of <paramref name="table"/> holds a character whose fold <see cref="Map"/> cannot write, or the
        /// migration stops here: a key folded otherwise than the app folds a typed term is a card the search box never
        /// finds, and a tag key the unique index compares wrongly.
        /// </summary>
        /// <remarks>
        /// The message names the rows by tenant and id, the first <see cref="ListedRows"/> of them, and counts the rest: the
        /// one who meets it has the site offline and no way to type the class of letters it looked for.
        /// </remarks>
        internal static string GuardFoldableSql(string table, string column) =>
            $"""
                DECLARE @rows int = (SELECT COUNT(*) FROM {table} WHERE {UnfoldableSql(column)});
                IF @rows > 0
                BEGIN
                    DECLARE @listed nvarchar(max) = (
                        SELECT STRING_AGG(CONVERT(nvarchar(max), CONCAT(N'tenant ', r.TenantId, N': ', r.Ids)), N'; ')
                                   WITHIN GROUP (ORDER BY r.TenantId)
                        FROM (
                            SELECT TenantId, STRING_AGG(CONVERT(nvarchar(max), Id), N', ') WITHIN GROUP (ORDER BY Id) AS Ids
                            FROM (
                                SELECT TOP ({ListedRows}) TenantId, Id
                                FROM {table}
                                WHERE {UnfoldableSql(column)}
                                ORDER BY TenantId, Id) f
                            GROUP BY TenantId) r);
                    DECLARE @message nvarchar(2048) = CONCAT(
                        N'TurkishNameKeys: ', @rows, N' rows of {table} hold a letter in {column} that folds into more ',
                        N'than one, such as a Hangul syllable (', @listed,
                        CASE WHEN @rows > {ListedRows} THEN CONCAT(N'; ', @rows - {ListedRows}, N' more') ELSE N'' END,
                        N'); no key is kept.');
                    THROW 50000, @message, 1;
                END
                """;

        /// <summary>Every card's key and every tag's key, folded from its name by <see cref="Map"/>.</summary>
        internal static string FillKeysSql(string cards, string tags) =>
            $"""
                DECLARE @from nvarchar(4000) = {Hex(Map.From)}, @to nvarchar(4000) = {Hex(Map.To)};
                UPDATE {cards} SET NameSearchKey = {Folded("FullName")};
                UPDATE {tags} SET NameKey = {Folded("Name")};
                """;

        /// <summary>
        /// No two live tags of a tenant read as one name, or the migration stops here and names them: which of the two
        /// stays is the tenant's to say, and the unique index would refuse both with no word of which.
        /// </summary>
        internal static string GuardClashesSql(string tags) =>
            $"""
                DECLARE @clashes nvarchar(max) = (
                    SELECT STRING_AGG(CONVERT(nvarchar(max), CONCAT(N'tenant ', c.TenantId, N': ', c.Names)), N'; ')
                    FROM (
                        SELECT TenantId,
                               STRING_AGG(CONVERT(nvarchar(max), Name), N', ') WITHIN GROUP (ORDER BY Id) AS Names
                        FROM {tags}
                        WHERE IsDeleted = 0
                        GROUP BY TenantId, NameKey
                        HAVING COUNT(*) > 1) c);
                IF @clashes IS NOT NULL
                BEGIN
                    DECLARE @message nvarchar(2048) = LEFT(
                        CONCAT(N'TurkishNameKeys: live tags that read as one name (', @clashes, N'); no key is kept.'),
                        2048);
                    THROW 50000, @message, 1;
                END
                """;

        /// <summary>Whether <paramref name="column"/> holds a character <see cref="Map"/> cannot fold.</summary>
        internal static string UnfoldableSql(string column) =>
            $"{column} COLLATE Latin1_General_100_BIN2 LIKE N'%[' + {Hex(Map.Unfoldable)} + N']%'";

        /// <summary><paramref name="column"/> through <see cref="Map"/>, compared character by character.</summary>
        internal static string Folded(string column) =>
            $"REPLACE(TRANSLATE({column} COLLATE Latin1_General_100_BIN2, @from, @to), NCHAR({(int)Dropped}), N'')";

        /// <summary>
        /// Text as its UTF-16 code units, low byte first: the script stays ASCII, so nothing that reads or rewrites it —
        /// an editor composing a letter with the mark after it — can change what the map holds.
        /// </summary>
        /// <remarks>
        /// Written unit by unit, not by an encoder: <c>Encoding.Unicode</c> writes a lone half of a letter beyond the plane
        /// as U+FFFD, and the guard's class is made of such halves.
        /// </remarks>
        internal static string Hex(string text) =>
            $"CONVERT(nvarchar(4000), 0x{string.Concat(text.Select(c => $"{c & 0xFF:X2}{c >> 8:X2}"))})";

        /// <summary>
        /// A step wrapped in <c>EXEC</c>, as Task 8's are: the idempotent script puts every step inside
        /// <c>IF … BEGIN … END</c>, and the columns it reads are added by the step before.
        /// </summary>
        private static void Exec(MigrationBuilder migrationBuilder, string sql) =>
            migrationBuilder.Sql($"EXEC(N'{sql.Replace("'", "''")}')");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. The indexes over the columns that change give way.
            migrationBuilder.DropIndex(name: "IX_CounterpartyTags_TenantId_Name", table: "CounterpartyTags");

            migrationBuilder.DropIndex(name: "IX_Counterparties_TenantId_FullName", table: "Counterparties");

            // 2. The keys, empty; every name folded, or none if one cannot be; no two live tags of a tenant on one key —
            //    before either column is made NOT NULL, so nothing is left half done.
            migrationBuilder.AddColumn<string>(
                name: "NameKey",
                table: "CounterpartyTags",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true,
                collation: "Latin1_General_100_BIN2"
            );

            migrationBuilder.AddColumn<string>(
                name: "NameSearchKey",
                table: "Counterparties",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                collation: "Latin1_General_100_BIN2"
            );

            Exec(migrationBuilder, GuardFoldableSql("[Counterparties]", "FullName"));
            Exec(migrationBuilder, GuardFoldableSql("[CounterpartyTags]", "Name"));
            Exec(migrationBuilder, FillKeysSql("[Counterparties]", "[CounterpartyTags]"));
            Exec(migrationBuilder, GuardClashesSql("[CounterpartyTags]"));

            migrationBuilder.AlterColumn<string>(
                name: "NameKey",
                table: "CounterpartyTags",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50,
                oldNullable: true,
                oldCollation: "Latin1_General_100_BIN2"
            );

            migrationBuilder.AlterColumn<string>(
                name: "NameSearchKey",
                table: "Counterparties",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true,
                oldCollation: "Latin1_General_100_BIN2"
            );

            // 3. A tag's name once among the tenant's live tags, as a user reads it; the name index carries the key.
            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyTags_TenantId_NameKey",
                table: "CounterpartyTags",
                columns: new[] { "TenantId", "NameKey" },
                unique: true,
                filter: "[IsDeleted] = 0"
            );

            migrationBuilder
                .CreateIndex(
                    name: "IX_Counterparties_TenantId_FullName",
                    table: "Counterparties",
                    columns: new[] { "TenantId", "FullName" }
                )
                .Annotation("SqlServer:Include", new[] { "NameSearchKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_CounterpartyTags_TenantId_NameKey", table: "CounterpartyTags");

            migrationBuilder.DropIndex(name: "IX_Counterparties_TenantId_FullName", table: "Counterparties");

            migrationBuilder.DropColumn(name: "NameKey", table: "CounterpartyTags");

            migrationBuilder.DropColumn(name: "NameSearchKey", table: "Counterparties");

            migrationBuilder.CreateIndex(
                name: "IX_CounterpartyTags_TenantId_Name",
                table: "CounterpartyTags",
                columns: new[] { "TenantId", "Name" },
                unique: true,
                filter: "[IsDeleted] = 0"
            );

            migrationBuilder.CreateIndex(
                name: "IX_Counterparties_TenantId_FullName",
                table: "Counterparties",
                columns: new[] { "TenantId", "FullName" }
            );
        }

        /// <summary>
        /// <c>FoldDiacritics</c> read one character at a time: <see cref="From"/> and <see cref="To"/> pair each character
        /// of the Basic Multilingual Plane the fold changes into one with what it becomes (or <see cref="Dropped"/>);
        /// <see cref="Unfoldable"/> is a <c>LIKE</c> class of the ones it cannot pair — those whose fold is longer than
        /// one character or that the fold refuses, and the first halves of the letters beyond that plane it changes.
        /// </summary>
        /// <remarks>
        /// Read from the fold itself, so the map is the app's rule and not a second one. One character at a time is
        /// the whole name's fold: the fold decomposes each letter on its own and keeps no mark, so the order marks are
        /// put in does not reach its result.
        /// </remarks>
        internal sealed record FoldMap(string From, string To, string Unfoldable)
        {
            public static FoldMap Build()
            {
                var from = new StringBuilder();
                var to = new StringBuilder();
                var unfoldable = new StringBuilder();
                var firstHangul = '가';
                var lastHangul = '힣';
                unfoldable.Append(firstHangul).Append('-').Append(lastHangul);

                for (var code = 0; code <= char.MaxValue; code++)
                {
                    var c = (char)code;
                    if (char.IsSurrogate(c) || (c >= firstHangul && c <= lastHangul))
                        continue;

                    string folded;
                    try
                    {
                        folded = c.ToString().FoldDiacritics();
                    }
                    catch (ArgumentException)
                    {
                        // A code point Unicode never assigns (U+FFFE): the fold refuses it.
                        unfoldable.Append(c);
                        continue;
                    }

                    if (folded.Length == 1 && folded[0] == c)
                        continue;

                    switch (folded.Length)
                    {
                        case 0:
                            from.Append(c);
                            to.Append(Dropped);
                            break;
                        case 1:
                            from.Append(c);
                            to.Append(folded[0]);
                            break;
                        default:
                            unfoldable.Append(c);
                            break;
                    }
                }

                // Beyond the plane SQL Server reads a letter as its two halves, and no map of one half can write a
                // letter the fold changes; a name holding a first half shared with one is left to the guard.
                var halves = new SortedSet<char>();
                for (var code = 0x10000; code <= 0x10FFFF; code++)
                {
                    var letter = char.ConvertFromUtf32(code);
                    if (halves.Contains(letter[0]))
                        continue;
                    try
                    {
                        if (letter.FoldDiacritics() != letter)
                            halves.Add(letter[0]);
                    }
                    catch (ArgumentException)
                    {
                        halves.Add(letter[0]);
                    }
                }

                foreach (var half in halves)
                    unfoldable.Append(half);

                return new FoldMap(from.ToString(), to.ToString(), unfoldable.ToString());
            }
        }
    }
}
