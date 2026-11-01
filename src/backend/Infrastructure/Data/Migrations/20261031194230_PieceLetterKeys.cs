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
    /// the Basic Multilingual Plane: which ones belong to a part (a letter, a digit, a mark, an apostrophe, each as the
    /// composition (NFC) leaves it), which of those the fold keeps, which of those fold into one letter and into which.
    /// Every other character parts the letters, the halves of anything beyond the plane among them, so the script holds
    /// no list of separators.</para>
    /// <para>The SQL walks each piece's writing a character at a time, numbers the parts between the separators, and takes
    /// a part whose only kept character folds into a letter: what <c>LetterKeyOf</c> asks of a part's fold, exactly one
    /// letter. It composes nothing: a composition joins a mark to the letter or the sign before it, and a mark is never
    /// kept and never parts, so the parts and their folds are the same either way, a character the composition takes
    /// beyond the plane being classed as one beyond it. <c>PieceLetterKeysMigrationTests</c> runs every character, each
    /// decomposed one, and pieces written every way, through both.</para>
    /// </remarks>
    public partial class PieceLetterKeys : Migration
    {
        /// <summary>The rule, character by character: what the SQL needs to read a piece as the app does.</summary>
        internal static readonly LetterMap Map = LetterMap.Build();

        /// <summary>Every piece's key, read from what is written on it by <see cref="Map"/>; a piece without any is "".</summary>
        /// <remarks>
        /// The places walked are 1 to 1,000: a piece's writing holds 500 characters at most
        /// (<c>TrackedOrderLine.PersonalizationMaxLength</c>), counted in UTF-16 units as SQL Server counts them.
        /// </remarks>
        internal static string FillKeysSql(string lines) =>
            $"""
                DECLARE @part nvarchar(4000) = N'[' + {Hex(Map.Part)} + N']',
                        @kept nvarchar(4000) = N'[' + {Hex(Map.Kept)} + N']',
                        @notALetter nvarchar(4000) = N'[' + {Hex(Map.NotALetter)} + N']',
                        @from nvarchar(4000) = {Hex(Map.From)},
                        @to nvarchar(4000) = {Hex(Map.To)};
                WITH Digits AS (SELECT n FROM (VALUES (0), (1), (2), (3), (4), (5), (6), (7), (8), (9)) d (n)),
                Places AS (SELECT a.n * 100 + b.n * 10 + c.n + 1 AS At FROM Digits a CROSS JOIN Digits b CROSS JOIN Digits c),
                Characters AS (
                    SELECT l.Id, p.At, SUBSTRING(l.Personalization, p.At, 1) COLLATE Latin1_General_100_BIN2 AS C
                    FROM {lines} l
                    JOIN Places p ON p.At <= DATALENGTH(l.Personalization) / 2
                    WHERE l.Personalization IS NOT NULL),
                Classed AS (
                    SELECT Id, At, C,
                           CASE WHEN C COLLATE Latin1_General_100_BIN2 LIKE @part THEN 1 ELSE 0 END AS InPart,
                           CASE WHEN C COLLATE Latin1_General_100_BIN2 LIKE @kept THEN 1 ELSE 0 END AS Kept
                    FROM Characters),
                Parted AS (
                    SELECT Id, C, InPart, Kept,
                           SUM(1 - InPart) OVER (PARTITION BY Id ORDER BY At ROWS UNBOUNDED PRECEDING) AS Part
                    FROM Classed),
                Charms AS (
                    SELECT Id, MIN(CASE WHEN Kept = 1 THEN C END) AS C
                    FROM Parted
                    WHERE InPart = 1
                    GROUP BY Id, Part
                    HAVING SUM(Kept) = 1),
                Letters AS (
                    SELECT Id, TRANSLATE(C COLLATE Latin1_General_100_BIN2, @from, @to) AS Letter
                    FROM Charms
                    WHERE C COLLATE Latin1_General_100_BIN2 NOT LIKE @notALetter),
                Keys AS (
                    SELECT Id,
                           STRING_AGG(Letter, N'') WITHIN GROUP (ORDER BY Letter COLLATE Latin1_General_100_BIN2) AS LetterKey
                    FROM Letters
                    GROUP BY Id)
                UPDATE l SET LetterKey = ISNULL(k.LetterKey, N'')
                FROM {lines} l
                LEFT JOIN Keys k ON k.Id = l.Id
                WHERE l.Personalization IS NOT NULL;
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
        /// <c>OrderSearchText.LetterKeyOf</c> read one character of the Basic Multilingual Plane at a time, each as the
        /// composition (NFC) leaves it.
        /// </summary>
        /// <param name="Part">
        /// A <c>LIKE</c> class, in ranges, of the characters a part is made of: the ones whose composed form holds no
        /// separator (<c>OrderSearchText.SeparatesLetters</c>) and nothing beyond the plane. Every other one parts the
        /// letters.
        /// </param>
        /// <param name="Kept">
        /// Of those, the ones the fold keeps (<c>OrderSearchText.Compact</c> is not empty), as a <c>LIKE</c> class. A mark
        /// and an apostrophe are in a part and fold away.
        /// </param>
        /// <param name="NotALetter">The kept characters whose fold is not one letter: a digit, a Hangul syllable.</param>
        /// <param name="From">The kept characters that fold into another letter: "İ", "Ş", "A".</param>
        /// <param name="To">What each of <paramref name="From"/> folds into: "i", "s", "a".</param>
        /// <remarks>
        /// Read from the rule itself, so the map is the app's rule and not a second one. U+FFFE is in no list: the fold
        /// refuses it, so no piece holding it is ever saved.
        /// </remarks>
        internal sealed record LetterMap(string Part, string Kept, string NotALetter, string From, string To)
        {
            public static LetterMap Build()
            {
                var part = new List<char>();
                var kept = new List<char>();
                var notALetter = new List<char>();
                var from = new StringBuilder();
                var to = new StringBuilder();

                for (var code = 0; code <= char.MaxValue; code++)
                {
                    var c = (char)code;
                    if (char.IsSurrogate(c))
                        continue;

                    string composed;
                    string folded;
                    try
                    {
                        composed = c.ToString().Normalize(NormalizationForm.FormC);
                        folded = OrderSearchText.Compact(c.ToString());
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }

                    if (composed.Any(n => char.IsSurrogate(n) || OrderSearchText.SeparatesLetters(n)))
                        continue;
                    part.Add(c);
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

                return new LetterMap(Ranges(part), Ranges(kept), Ranges(notALetter), from.ToString(), to.ToString());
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
