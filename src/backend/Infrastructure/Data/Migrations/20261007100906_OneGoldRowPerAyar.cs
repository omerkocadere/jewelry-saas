using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Gold is one valuable, held by karat: hurda and gram altın stop being two kinds with two rate tables.
    /// </summary>
    /// <remarks>
    /// <para><b>What moves.</b> The scrap table is the gold table (renamed, its figures kept). The bar table is
    /// the silver bar's alone — a gold bar row is deleted, because gram altın is now the 24K row of the gold
    /// table, but the 24K bar row's satış is carried onto that row first: it is the price the shop set for gram
    /// altın, and dropping it would sell gram altın at the hurda figure from the next sale on. Every stored line that said <c>ValuableKind.GoldBar</c> (4) now says <c>Gold</c> (3), and a fiş
    /// tender that said <c>TenderKind.GoldBar</c> (6) says <c>Gold</c> (4); the two numbers stay reserved in the
    /// enums so nothing stores them again.</para>
    ///
    /// <para><b>Folding, not converting.</b> A drawer that held both 24K hurda and gram altın holds one row of
    /// 24K gold afterwards, with the two quantities added — the three tables that key a row by its valuable
    /// (<c>VaultBalances</c>, <c>VaultCountLines</c>, <c>VaultTransferItems</c>) would otherwise collide on
    /// their unique index. The other tables carry no such constraint and are simply restated.</para>
    ///
    /// <para><b>A screen's saved lines</b> are asset keys in a JSON array: <c>SCRAP:n</c> and <c>BAR:24</c> are now
    /// <c>GOLD:n</c>, and the 22K and 14K bars, which never exist again, are dropped from it.</para>
    /// </remarks>
    public partial class OneGoldRowPerAyar : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── The rate tables ───────────────────────────────────────────────────────────────────────
            migrationBuilder.DropPrimaryKey(name: "PK_TenantScrapRates", table: "TenantScrapRates");
            migrationBuilder.RenameTable(name: "TenantScrapRates", newName: "TenantGoldRates");
            migrationBuilder.AddPrimaryKey(name: "PK_TenantGoldRates", table: "TenantGoldRates", column: "Id");
            migrationBuilder.RenameIndex(
                name: "IX_TenantScrapRates_TenantId_Purity",
                table: "TenantGoldRates",
                newName: "IX_TenantGoldRates_TenantId_Purity"
            );

            // Gram altın is the 24K row of the gold table, so the figures a shop set for it on the 24K bar row
            // move there before the bar rows go. The satış is gram altın's — the only 24K figure the counter
            // charges — and is carried as it was, premium and all. A shop that already has a 24K gold row keeps
            // its alış and çarpan; one that had only the bar row gets the bar's, held to the 995 hallmark and in
            // alış ≤ çarpan ≤ satış order, the two rules the gold sheet now enforces. The 14K and 22K bar rows
            // have nothing to key.
            migrationBuilder.Sql(
                """
                UPDATE g
                SET g.SellFineness = CASE WHEN b.SellFineness > g.PureFineness THEN b.SellFineness ELSE g.PureFineness END
                FROM TenantGoldRates g
                JOIN TenantBarRates b ON b.TenantId = g.TenantId AND b.Purity = 24
                WHERE g.Purity = 24;

                INSERT INTO TenantGoldRates (TenantId, Purity, BuyFineness, SellFineness, PureFineness, Created, CreatedBy)
                SELECT b.TenantId, 24,
                       CASE WHEN b.BuyFineness < p.Pure THEN b.BuyFineness ELSE p.Pure END,
                       CASE WHEN b.SellFineness > p.Pure THEN b.SellFineness ELSE p.Pure END,
                       p.Pure,
                       b.Created, b.CreatedBy
                FROM TenantBarRates b
                CROSS APPLY (SELECT CASE WHEN b.PureFineness < 0.995 THEN b.PureFineness ELSE 0.995 END AS Pure) p
                WHERE b.Purity = 24
                  AND NOT EXISTS (SELECT 1 FROM TenantGoldRates g WHERE g.TenantId = b.TenantId AND g.Purity = 24);

                DELETE FROM TenantBarRates WHERE Purity <> 999;
                """
            );

            migrationBuilder.DropPrimaryKey(name: "PK_TenantBarRates", table: "TenantBarRates");
            migrationBuilder.RenameTable(name: "TenantBarRates", newName: "TenantSilverBarRates");
            migrationBuilder.AddPrimaryKey(name: "PK_TenantSilverBarRates", table: "TenantSilverBarRates", column: "Id");
            migrationBuilder.RenameIndex(
                name: "IX_TenantBarRates_TenantId_Purity",
                table: "TenantSilverBarRates",
                newName: "IX_TenantSilverBarRates_TenantId_Purity"
            );

            // ── What the drawers and the fişler hold: ValuableKind 4 (GoldBar) is 3 (Gold) ────────────
            migrationBuilder.Sql(
                """
                -- A drawer's balance, one row per valuable: the gram altın joins the same karat's gold row.
                UPDATE s SET s.Quantity = s.Quantity + b.Quantity
                FROM VaultBalances s
                JOIN VaultBalances b ON b.VaultId = s.VaultId AND b.Purity = s.Purity AND b.Kind = 4
                WHERE s.Kind = 3;

                DELETE b FROM VaultBalances b
                WHERE b.Kind = 4
                  AND EXISTS (SELECT 1 FROM VaultBalances s WHERE s.VaultId = b.VaultId AND s.Purity = b.Purity AND s.Kind = 3);

                UPDATE VaultBalances SET Kind = 3 WHERE Kind = 4;

                -- A count's line, one per valuable: both the figure counted and the figure expected add up.
                -- Counted and Difference are null for a line not counted yet, and NULL + 50 is NULL: a line
                -- counted on one side keeps its figure, and only two uncounted lines stay uncounted.
                UPDATE s SET s.CountedQuantity = CASE WHEN s.CountedQuantity IS NULL AND b.CountedQuantity IS NULL THEN NULL
                                                      ELSE ISNULL(s.CountedQuantity, 0) + ISNULL(b.CountedQuantity, 0) END,
                             s.ExpectedQuantity = s.ExpectedQuantity + b.ExpectedQuantity,
                             s.Difference = CASE WHEN s.Difference IS NULL AND b.Difference IS NULL THEN NULL
                                                 ELSE ISNULL(s.Difference, 0) + ISNULL(b.Difference, 0) END
                FROM VaultCountLines s
                JOIN VaultCountLines b ON b.VaultCountId = s.VaultCountId AND b.Purity = s.Purity AND b.Kind = 4
                WHERE s.Kind = 3;

                DELETE b FROM VaultCountLines b
                WHERE b.Kind = 4
                  AND EXISTS (SELECT 1 FROM VaultCountLines s WHERE s.VaultCountId = b.VaultCountId AND s.Purity = b.Purity AND s.Kind = 3);

                UPDATE VaultCountLines SET Kind = 3 WHERE Kind = 4;

                -- A transfer's line, one per valuable.
                UPDATE s SET s.Quantity = s.Quantity + b.Quantity
                FROM VaultTransferItems s
                JOIN VaultTransferItems b ON b.VaultTransferId = s.VaultTransferId AND b.Purity = s.Purity AND b.Kind = 4
                WHERE s.Kind = 3;

                DELETE b FROM VaultTransferItems b
                WHERE b.Kind = 4
                  AND EXISTS (SELECT 1 FROM VaultTransferItems s WHERE s.VaultTransferId = b.VaultTransferId AND s.Purity = b.Purity AND s.Kind = 3);

                UPDATE VaultTransferItems SET Kind = 3 WHERE Kind = 4;

                -- Movements and fiş lines are history, never unique by valuable: restated as they stand.
                UPDATE VaultMovements SET Kind = 3 WHERE Kind = 4;
                UPDATE SaleDocumentItems SET Kind = 3 WHERE Kind = 4;
                UPDATE SaleDocumentTenders SET Kind = 3 WHERE Kind = 4;

                -- The instrument a tender was handed over as: TenderKind 6 (GoldBar) is 4 (Gold).
                UPDATE SaleDocumentTenders SET TenderKind = 4 WHERE TenderKind = 6;
                """
            );

            // ── A screen's saved lines ────────────────────────────────────────────────────────────────
            // A key is removed wherever it stands: after a comma, first with others behind it, or alone. The
            // 22K and 14K bars go entirely; gram altın goes where the screen also shows 24K hurda, because both
            // become GOLD:24 and the line would otherwise be listed twice.
            migrationBuilder.Sql(
                """
                UPDATE PriceScreens
                SET VisibleAssets = REPLACE(REPLACE(REPLACE(VisibleAssets, ',"BAR:24"', ''), '"BAR:24",', ''), '["BAR:24"]', '[]')
                WHERE VisibleAssets LIKE '%"BAR:24"%' AND VisibleAssets LIKE '%"SCRAP:24"%';

                UPDATE PriceScreens
                SET VisibleAssets = REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                        VisibleAssets,
                        ',"BAR:22"', ''), '"BAR:22",', ''), '["BAR:22"]', '[]'),
                        ',"BAR:14"', ''), '"BAR:14",', ''), '["BAR:14"]', '[]'),
                        '"BAR:', '"GOLD:'),
                        '"SCRAP:', '"GOLD:')
                WHERE VisibleAssets LIKE '%"BAR:%' OR VisibleAssets LIKE '%"SCRAP:%';
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The tables go back to their old names. The lines folded into Gold stay folded: a drawer's 24K
            // gold cannot be told apart again into what was hurda and what was gram altın, and nothing asks it to.
            migrationBuilder.DropPrimaryKey(name: "PK_TenantSilverBarRates", table: "TenantSilverBarRates");
            migrationBuilder.RenameTable(name: "TenantSilverBarRates", newName: "TenantBarRates");
            migrationBuilder.AddPrimaryKey(name: "PK_TenantBarRates", table: "TenantBarRates", column: "Id");
            migrationBuilder.RenameIndex(
                name: "IX_TenantSilverBarRates_TenantId_Purity",
                table: "TenantBarRates",
                newName: "IX_TenantBarRates_TenantId_Purity"
            );

            migrationBuilder.DropPrimaryKey(name: "PK_TenantGoldRates", table: "TenantGoldRates");
            migrationBuilder.RenameTable(name: "TenantGoldRates", newName: "TenantScrapRates");
            migrationBuilder.AddPrimaryKey(name: "PK_TenantScrapRates", table: "TenantScrapRates", column: "Id");
            migrationBuilder.RenameIndex(
                name: "IX_TenantGoldRates_TenantId_Purity",
                table: "TenantScrapRates",
                newName: "IX_TenantScrapRates_TenantId_Purity"
            );
        }
    }
}
