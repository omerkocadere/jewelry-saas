using System.Text;
using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// A piece is found by its letters in any order: each keeps its letter charms, folded and sorted, in
    /// <c>TrackedOrderLine.LetterKey</c> (<c>OrderSearchText.LetterKeyOf</c>), indexed for the tenant. The pieces already
    /// taken get theirs here, by SQL generated from that rule.
    /// </summary>
    /// <remarks>
    /// <para>SQL cannot call the app, so <see cref="Map"/> reads the rule one character at a time, over every character of
    /// the Basic Multilingual Plane: which ones part the letters, which ones the fold keeps, which of those fold into one
    /// letter and into which. The rule is a fold one character at a time: it decomposes each character on its own and
    /// keeps no mark, and nothing beyond the plane counts. <c>PieceLetterKeysMigrationTests</c> runs every character, and
    /// pieces written every way, through both.</para>
    /// <para>For each part between separators the SQL finds the first character the fold keeps, and the part is a letter
    /// when no second one follows and that one folds into a letter: what <c>LetterKeyOf</c> asks of its fold, exactly
    /// one letter.</para>
    /// </remarks>
    public partial class PieceLetterKeys : Migration
    {
        /// <summary>The rule, character by character: what the SQL needs to read a piece as the app does.</summary>
        internal static readonly LetterMap Map = LetterMap.Build();

        /// <summary>Every piece's key, read from what is written on it by <see cref="Map"/>; a piece without any is "".</summary>
        internal static string FillKeysSql(string lines) =>
            $"""
                DECLARE @separators nvarchar(4000) = {Hex(Map.Separators)},
                        @kept nvarchar(4000) = N'%[' + {Hex(Map.Kept)} + N']%',
                        @notALetter nvarchar(4000) = N'[' + {Hex(Map.NotALetter)} + N']',
                        @from nvarchar(4000) = {Hex(Map.From)},
                        @to nvarchar(4000) = {Hex(Map.To)};
                UPDATE {lines} SET LetterKey = ISNULL((
                    SELECT STRING_AGG(k.Letter, N'') WITHIN GROUP (ORDER BY k.Letter COLLATE Latin1_General_100_BIN2)
                    FROM STRING_SPLIT(
                        TRANSLATE(Personalization COLLATE Latin1_General_100_BIN2, @separators,
                                  REPLICATE(N',', {Map.Separators.Length})),
                        N',') s
                    CROSS APPLY (SELECT s.value COLLATE Latin1_General_100_BIN2 AS Part) p
                    CROSS APPLY (SELECT PATINDEX(@kept, p.Part) AS At) f
                    CROSS APPLY (SELECT TRANSLATE(SUBSTRING(p.Part, f.At, 1), @from, @to) AS Letter) k
                    WHERE f.At > 0
                      AND PATINDEX(@kept, STUFF(p.Part, f.At, 1, N'')) = 0
                      AND SUBSTRING(p.Part, f.At, 1) NOT LIKE @notALetter), N'')
                WHERE Personalization IS NOT NULL;
                """;

        /// <summary>
        /// Text as its UTF-16 code units, low byte first: the script stays ASCII, so nothing that reads or rewrites it — an
        /// editor composing a letter with the mark after it — can change what the map holds.
        /// </summary>
        private static string Hex(string text) =>
            $"CONVERT(nvarchar(4000), 0x{string.Concat(text.Select(c => $"{c & 0xFF:X2}{c >> 8:X2}"))})";

        /// <summary>
        /// A step wrapped in <c>EXEC</c>: the idempotent script puts every step inside <c>IF … BEGIN … END</c>, and the
        /// column it writes is added by the step before.
        /// </summary>
        private static void Exec(MigrationBuilder migrationBuilder, string sql) =>
            migrationBuilder.Sql($"EXEC(N'{sql.Replace("'", "''")}')");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. The key, "" for every piece; then each piece that holds writing gets its letters.
            migrationBuilder.AddColumn<string>(
                name: "LetterKey",
                table: "TrackedOrderLines",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2"
            );

            Exec(migrationBuilder, FillKeysSql("[TrackedOrderLines]"));

            // 2. A tenant's keys, each with its order: the pattern is read here, and the exact set is a seek.
            migrationBuilder
                .CreateIndex(
                    name: "IX_TrackedOrderLines_TenantId_LetterKey",
                    table: "TrackedOrderLines",
                    columns: new[] { "TenantId", "LetterKey" }
                )
                .Annotation("SqlServer:Include", new[] { "TrackedOrderId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_TrackedOrderLines_TenantId_LetterKey", table: "TrackedOrderLines");

            migrationBuilder.DropColumn(name: "LetterKey", table: "TrackedOrderLines");
        }

        /// <summary>
        /// <c>OrderSearchText.LetterKeyOf</c> read one character of the Basic Multilingual Plane at a time.
        /// </summary>
        /// <param name="Separators">The characters that part the letters (<c>OrderSearchText.SeparatesLetters</c>).</param>
        /// <param name="Kept">
        /// A <c>LIKE</c> class, in ranges, of the characters the fold keeps (<c>OrderSearchText.Compact</c> is not empty).
        /// Every other one, the halves of a character beyond the plane among them, folds away.
        /// </param>
        /// <param name="NotALetter">The kept characters whose fold is not one letter: a digit, a Hangul syllable.</param>
        /// <param name="From">The kept characters that fold into another letter: "İ", "Ş", "A".</param>
        /// <param name="To">What each of <paramref name="From"/> folds into: "i", "s", "a".</param>
        /// <remarks>
        /// Read from the rule itself, so the map is the app's rule and not a second one. U+FFFE is in no list: the fold
        /// refuses it, so no piece holding it is ever saved.
        /// </remarks>
        internal sealed record LetterMap(string Separators, string Kept, string NotALetter, string From, string To)
        {
            public static LetterMap Build()
            {
                var separators = new StringBuilder();
                var kept = new List<char>();
                var notALetter = new List<char>();
                var from = new StringBuilder();
                var to = new StringBuilder();

                for (var code = 0; code <= char.MaxValue; code++)
                {
                    var c = (char)code;
                    if (char.IsSurrogate(c))
                        continue;
                    if (OrderSearchText.SeparatesLetters(c))
                    {
                        separators.Append(c);
                        continue;
                    }

                    string folded;
                    try
                    {
                        folded = OrderSearchText.Compact(c.ToString());
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }

                    if (folded.Length == 0)
                        continue;
                    kept.Add(c);
                    if (folded.Length != 1 || !char.IsLetter(folded[0]))
                        notALetter.Add(c);
                    else if (folded[0] != c)
                    {
                        from.Append(c);
                        to.Append(folded[0]);
                    }
                }

                return new LetterMap(
                    separators.ToString(),
                    Ranges(kept),
                    Ranges(notALetter),
                    from.ToString(),
                    to.ToString()
                );
            }

            /// <summary>Ascending characters as the inside of a <c>LIKE</c> class: each run of neighbours as "first-last".</summary>
            private static string Ranges(List<char> characters)
            {
                var ranges = new StringBuilder();
                var first = 0;
                while (first < characters.Count)
                {
                    var last = first;
                    while (last + 1 < characters.Count && characters[last + 1] == characters[last] + 1)
                        last++;
                    ranges.Append(characters[first]);
                    if (last > first)
                        ranges.Append('-').Append(characters[last]);
                    first = last + 1;
                }

                return ranges.ToString();
            }
        }
    }
}
