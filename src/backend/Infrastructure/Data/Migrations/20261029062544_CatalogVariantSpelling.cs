using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Every catalogue product's variant values in the one spelling a piece stores, as the catalogue read now writes them
    /// (<c>CatalogVariant.Spelt</c>): each value spelt as <see cref="LineChoices"/> spells it and clipped to 200, a blank
    /// one dropped, two that spell the same kept once where the first stood. A product the web shop no longer sells is
    /// never read from it again, so this is the one pass that reaches it.
    /// </summary>
    public partial class CatalogVariantSpelling : Migration
    {
        /// <summary>
        /// Each product's variants rebuilt in their order, each variant's values in the order they first appear. Only a
        /// product whose values change is written: the lists are compared as values, not as the stored text, which EF writes
        /// with its letters escaped ("Ü" as \u00DC) and <c>STRING_ESCAPE</c> does not. One grouping per step — the values per
        /// variant, then the variants per product — as SQL Server orders only one aggregate's rows per scope.
        /// </summary>
        internal static string SpellVariantsSql(string products) =>
            $"""
            WITH Spelt AS (
                SELECT p.Id, CAST(v.[key] AS int) AS Variant, t.Value, MIN(CAST(x.[key] AS int)) AS First
                FROM {products} p
                CROSS APPLY OPENJSON(p.Variants) v
                CROSS APPLY OPENJSON(v.value, '$.Values') x
                CROSS APPLY (SELECT LEFT({LineChoices.Spelt("x.value")}, 200) AS Value) t
                WHERE t.Value <> N''
                GROUP BY p.Id, v.[key], t.Value
            ),
            Lists AS (
                SELECT Id, Variant,
                       N'[' + STRING_AGG(N'"' + STRING_ESCAPE(Value, 'json') + N'"', N',') WITHIN GROUP (ORDER BY First)
                       + N']' AS List
                FROM Spelt
                GROUP BY Id, Variant
            ),
            Stored AS (
                SELECT p.Id, CAST(v.[key] AS int) AS Variant,
                       N'[' + STRING_AGG(N'"' + STRING_ESCAPE(x.value, 'json') + N'"', N',')
                                  WITHIN GROUP (ORDER BY CAST(x.[key] AS int))
                       + N']' AS List
                FROM {products} p
                CROSS APPLY OPENJSON(p.Variants) v
                CROSS APPLY OPENJSON(v.value, '$.Values') x
                GROUP BY p.Id, v.[key]
            ),
            Rebuilt AS (
                SELECT p.Id,
                       N'[' + STRING_AGG(
                                  CAST(JSON_MODIFY(v.value, '$.Values', JSON_QUERY(COALESCE(l.List, N'[]'))) AS nvarchar(max)),
                                  N',') WITHIN GROUP (ORDER BY CAST(v.[key] AS int))
                       + N']' AS Variants,
                       MAX(CASE WHEN COALESCE(l.List, N'[]') <> COALESCE(o.List, N'[]') COLLATE Latin1_General_100_BIN2
                                THEN 1 ELSE 0 END) AS Changed
                FROM {products} p
                CROSS APPLY OPENJSON(p.Variants) v
                LEFT JOIN Lists l ON l.Id = p.Id AND l.Variant = CAST(v.[key] AS int)
                LEFT JOIN Stored o ON o.Id = p.Id AND o.Variant = CAST(v.[key] AS int)
                GROUP BY p.Id
            )
            UPDATE p
            SET Variants = r.Variants
            FROM {products} p
            JOIN Rebuilt r ON r.Id = p.Id
            WHERE r.Changed = 1
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(SpellVariantsSql("OrderCatalogProducts"));

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the old spelling held nothing the new one lost, and a catalogue read writes the new one anyway.
        }
    }
}
