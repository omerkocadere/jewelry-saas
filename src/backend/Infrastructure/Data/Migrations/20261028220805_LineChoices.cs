using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// A piece's choices become rows: its six text columns (figure, chain, size, plating, stone, design) and its JSON list
    /// of the web shop's other options turn into one <c>TrackedOrderLineChoices</c> row per value, and the piece gets its
    /// order's shop number, held to it by composite keys. The stored text is converted, not dropped: a column a product
    /// files two or more options under held them joined ("NAZAR, KALP"), split here in option order; any other value goes
    /// under the option whose list holds it, or under none. A count stops the migration before a column is dropped if a
    /// value found no row.
    /// </summary>
    public partial class LineChoices : Migration
    {
        /// <summary>The old columns by the <c>LineField</c> each was: Figure 2, ChainType 3, Size 4 … DesignTemplate 7.</summary>
        private static readonly (int Field, string Column)[] Columns =
        [
            (2, "Figure"),
            (3, "ChainType"),
            (4, "Size"),
            (5, "Plating"),
            (6, "StoneStyle"),
            (7, "DesignTemplate"),
        ];

        /// <summary>The web shop's options no column took (<c>LineField.Ignored</c>).</summary>
        private const int Ignored = 8;

        /// <summary>Every piece takes its order's shop number.</summary>
        internal static string FillLineTenantSql(string lines, string orders) =>
            $"""
            UPDATE l
            SET TenantId = o.TenantId
            FROM {lines} l
            JOIN {orders} o ON o.Id = l.TrackedOrderId
            """;

        /// <summary>
        /// A value in its one spelling, as <c>OrderText.Choice</c> writes it: tabs, line breaks and no-break spaces read as
        /// spaces, every run of spaces one, trimmed. Compared byte for byte, so the helper character is matched as itself.
        /// </summary>
        internal static string Spelt(string text) =>
            "REPLACE(REPLACE(REPLACE(LTRIM(RTRIM("
            + $"REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(({text}) COLLATE Latin1_General_100_BIN2, "
            + "NCHAR(9), N' '), NCHAR(10), N' '), NCHAR(11), N' '), NCHAR(12), N' '), NCHAR(13), N' '), NCHAR(160), N' ')"
            + ")), N' ', N' ' + NCHAR(1)), NCHAR(1) + N' ', N''), NCHAR(1), N'')";

        /// <summary>
        /// Every non-blank value the old shape holds, one per row: a column's text split on ", " when its product files two
        /// or more options under that column (part 0, 1 … in the text's order), else whole; each extra option a row of
        /// field 8, its value read as text whatever its length, a number as its digits. <c>Options</c> ranks a product's
        /// options per field by their place in its variants.
        /// </summary>
        private static string ValuesSql(string lines, string products, string mappings) =>
            $"""
            WITH Options AS (
                SELECT p.Id AS ProductId,
                       m.Field,
                       JSON_VALUE(v.value, '$.Name') AS Name,
                       v.value AS Variant,
                       ROW_NUMBER() OVER (PARTITION BY p.Id, m.Field ORDER BY CAST(v.[key] AS int)) AS Rank
                FROM {products} p
                CROSS APPLY OPENJSON(p.Variants) v
                JOIN {mappings} m
                  ON m.TenantId = p.TenantId
                 AND m.VariantTypeName COLLATE Latin1_General_100_BIN2
                     = JSON_VALUE(v.value, '$.Name') COLLATE Latin1_General_100_BIN2
            ),
            Texts AS (
                SELECT l.Id AS LineId,
                       l.TenantId,
                       l.CatalogProductId,
                       c.Field,
                       {Spelt("c.Text")} AS Text,
                       (SELECT COUNT(*) FROM Options o WHERE o.ProductId = l.CatalogProductId AND o.Field = c.Field)
                           AS OptionCount
                FROM {lines} l
                CROSS APPLY (VALUES {string.Join(", ", Columns.Select(c => $"({c.Field}, l.{c.Column})"))}) c(Field, Text)
            ),
            Parts AS (
                SELECT t.LineId, t.TenantId, t.CatalogProductId, t.Field, t.OptionCount,
                       CAST(s.[key] AS int) AS Part,
                       {Spelt("s.value")} AS Value,
                       CAST(NULL AS nvarchar(200)) AS Extra
                FROM Texts t
                CROSS APPLY OPENJSON(
                    N'["'
                    + CASE WHEN t.OptionCount >= 2
                           THEN REPLACE(STRING_ESCAPE(t.Text, 'json'), N', ', N'","')
                           ELSE STRING_ESCAPE(t.Text, 'json')
                      END
                    + N'"]') s
                WHERE t.Text <> N''
                UNION ALL
                SELECT l.Id, l.TenantId, l.CatalogProductId, {Ignored}, 0,
                       CAST(e.[key] AS int),
                       LEFT({Spelt("x.Value")}, 200),
                       LEFT(x.Name, 200)
                FROM {lines} l
                CROSS APPLY OPENJSON(l.ExtraOptions) e
                CROSS APPLY OPENJSON(e.value) WITH (Name nvarchar(max) '$.Name', Value nvarchar(max) '$.Value') x
            ),
            Chosen AS (
                SELECT * FROM Parts WHERE Value <> N''
            )
            """;

        /// <summary>
        /// The rows, named by their option: a split part by its place (the second part under the second option, a part
        /// past the last under none), a whole value by the option whose values hold it, an extra by its own name. Each
        /// row's place on the piece is the columns' order, then the parts', then the extras'.
        /// </summary>
        internal static string FillChoicesSql(string lines, string products, string mappings, string choices) =>
            $"""
            {ValuesSql(lines, products, mappings)}
            INSERT INTO {choices} (TenantId, TrackedOrderLineId, Field, [Option], Value, Position)
            SELECT c.TenantId,
                   c.LineId,
                   c.Field,
                   CASE
                       WHEN c.Field = {Ignored} THEN c.Extra
                       WHEN c.OptionCount >= 2 THEN (
                           SELECT o.Name FROM Options o
                           WHERE o.ProductId = c.CatalogProductId AND o.Field = c.Field AND o.Rank = c.Part + 1)
                       ELSE (
                           SELECT TOP (1) o.Name
                           FROM Options o
                           CROSS APPLY OPENJSON(o.Variant, '$.Values') x
                           WHERE o.ProductId = c.CatalogProductId AND o.Field = c.Field AND {Spelt("x.value")} = c.Value
                           ORDER BY o.Rank)
                   END,
                   c.Value,
                   ROW_NUMBER() OVER (PARTITION BY c.LineId ORDER BY c.Field, c.Part) - 1
            FROM Chosen c
            """;

        /// <summary>
        /// Every value found a row, or the migration stops here and no column is dropped. Counted apart from the fill, so a
        /// value the fill cannot read is missed by it and not by the count: each column's non-blank text once, or its
        /// non-blank parts where its product files two or more options under it; each extra option once, unless its value
        /// is a blank text — a value that is no text (an object, a list, a null) is counted, and has no row.
        /// </summary>
        internal static string GuardSql(string lines, string products, string mappings, string choices) =>
            $"""
            DECLARE @values int, @extras int, @rows int;
            WITH Filed AS (
                SELECT p.Id AS ProductId, m.Field, COUNT(*) AS Options
                FROM {products} p
                CROSS APPLY OPENJSON(p.Variants) WITH (Name nvarchar(max) '$.Name') v
                JOIN {mappings} m
                  ON m.TenantId = p.TenantId
                 AND m.VariantTypeName COLLATE Latin1_General_100_BIN2 = v.Name COLLATE Latin1_General_100_BIN2
                GROUP BY p.Id, m.Field
            ),
            Texts AS (
                SELECT l.CatalogProductId, c.Field, {Spelt("c.Text")} AS Text
                FROM {lines} l
                CROSS APPLY (VALUES {string.Join(", ", Columns.Select(c => $"({c.Field}, l.{c.Column})"))}) c(Field, Text)
            )
            SELECT @values = COALESCE(SUM(n.Parts), 0)
            FROM Texts t
            LEFT JOIN Filed f ON f.ProductId = t.CatalogProductId AND f.Field = t.Field
            CROSS APPLY (
                SELECT CASE WHEN f.Options >= 2
                            THEN (SELECT COUNT(*)
                                  FROM STRING_SPLIT(REPLACE(t.Text, N', ', NCHAR(30)), NCHAR(30)) s
                                  WHERE LTRIM(RTRIM(s.value)) <> N'')
                            ELSE 1
                       END AS Parts) n
            WHERE t.Text <> N'';
            SELECT @extras = COUNT(*)
            FROM {lines} l
            CROSS APPLY OPENJSON(l.ExtraOptions) e
            WHERE NOT EXISTS (
                SELECT 1 FROM OPENJSON(e.value) v
                WHERE v.[key] = N'Value' AND v.type = 1 AND {Spelt("v.value")} = N'');
            SET @values = @values + @extras;
            SELECT @rows = COUNT(*) FROM {choices};
            IF @values <> @rows
            BEGIN
                DECLARE @message nvarchar(2048) =
                    CONCAT(N'LineChoices: ', @values, N' stored values but ', @rows, N' choice rows; nothing is dropped.');
                THROW 50000, @message, 1;
            END
            """;

        /// <summary>
        /// The way back: each column written from its rows, two values joined with ", " in their order as the column held
        /// them, and the extras as the JSON list they were.
        /// </summary>
        internal static string RestoreColumnsSql(string lines, string choices) =>
            $"""
            UPDATE l
            SET {string.Join(
                ",\n    ",
                Columns.Select(c =>
                    $"{c.Column} = (SELECT LEFT(STRING_AGG(c.Value, N', ') WITHIN GROUP (ORDER BY c.Position), 200) "
                    + $"FROM {choices} c WHERE c.TrackedOrderLineId = l.Id AND c.Field = {c.Field})"
                )
            )},
                ExtraOptions = COALESCE((
                    SELECT COALESCE(c.[Option], N'') AS [Name], c.Value AS [Value]
                    FROM {choices} c
                    WHERE c.TrackedOrderLineId = l.Id AND c.Field = {Ignored}
                    ORDER BY c.Position
                    FOR JSON PATH), N'[]')
            FROM {lines} l
            """;

        /// <summary>A data step, wrapped so a script that applies the migration as one batch compiles it after the columns exist.</summary>
        private static void Exec(MigrationBuilder migrationBuilder, string sql) =>
            migrationBuilder.Sql($"EXEC(N'{sql.Replace("'", "''")}')");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "TrackedOrderLines",
                type: "int",
                nullable: false,
                defaultValue: 0);

            Exec(migrationBuilder, FillLineTenantSql("[TrackedOrderLines]", "[TrackedOrders]"));

            migrationBuilder.AddUniqueConstraint(
                name: "AK_TrackedOrders_TenantId_Id",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_TrackedOrderLines_TenantId_Id",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "TrackedOrderId" });

            // The composite key replaces the one on the order's id alone: SQL Server takes one cascading path from an
            // order to its pieces, not two.
            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderLines_TrackedOrders_TrackedOrderId",
                table: "TrackedOrderLines");

            // A piece left with no shop, or another's, has no order under that pair: the key refuses it here.
            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderLines_TrackedOrders_TenantId_TrackedOrderId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "TrackedOrderId" },
                principalTable: "TrackedOrders",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.CreateTable(
                name: "TrackedOrderLineChoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    TrackedOrderLineId = table.Column<int>(type: "int", nullable: false),
                    Field = table.Column<int>(type: "int", nullable: false),
                    Option = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true, collation: "Latin1_General_100_BIN2"),
                    Value = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackedOrderLineChoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackedOrderLineChoices_TrackedOrderLines_TenantId_TrackedOrderLineId",
                        columns: x => new { x.TenantId, x.TrackedOrderLineId },
                        principalTable: "TrackedOrderLines",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLineChoices_Field_Value_TenantId",
                table: "TrackedOrderLineChoices",
                columns: new[] { "Field", "Value", "TenantId" })
                .Annotation("SqlServer:Include", new[] { "TrackedOrderLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLineChoices_TenantId_TrackedOrderLineId",
                table: "TrackedOrderLineChoices",
                columns: new[] { "TenantId", "TrackedOrderLineId" });

            Exec(
                migrationBuilder,
                FillChoicesSql("[TrackedOrderLines]", "[OrderCatalogProducts]", "[VariantFieldMappings]", "[TrackedOrderLineChoices]"));
            Exec(
                migrationBuilder,
                GuardSql("[TrackedOrderLines]", "[OrderCatalogProducts]", "[VariantFieldMappings]", "[TrackedOrderLineChoices]"));

            foreach (var (_, column) in Columns)
                migrationBuilder.DropColumn(name: column, table: "TrackedOrderLines");

            migrationBuilder.DropColumn(
                name: "ExtraOptions",
                table: "TrackedOrderLines");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (_, column) in Columns)
                migrationBuilder.AddColumn<string>(
                    name: column,
                    table: "TrackedOrderLines",
                    type: "nvarchar(200)",
                    maxLength: 200,
                    nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExtraOptions",
                table: "TrackedOrderLines",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            Exec(migrationBuilder, RestoreColumnsSql("[TrackedOrderLines]", "[TrackedOrderLineChoices]"));

            migrationBuilder.DropTable(
                name: "TrackedOrderLineChoices");

            // One cascading path from an order to its pieces at a time.
            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrderLines_TrackedOrders_TenantId_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrderLines_TrackedOrders_TrackedOrderId",
                table: "TrackedOrderLines",
                column: "TrackedOrderId",
                principalTable: "TrackedOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.DropUniqueConstraint(
                name: "AK_TrackedOrderLines_TenantId_Id",
                table: "TrackedOrderLines");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_TrackedOrders_TenantId_Id",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "TrackedOrderLines");
        }
    }
}
