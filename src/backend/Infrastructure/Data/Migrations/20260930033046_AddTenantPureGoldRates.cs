using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantPureGoldRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TenantPureGoldRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    BuyFineness = table.Column<decimal>(type: "decimal(6,4)", precision: 6, scale: 4, nullable: false),
                    SellFineness = table.Column<decimal>(type: "decimal(6,4)", precision: 6, scale: 4, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantPureGoldRates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantPureGoldRates_TenantId",
                table: "TenantPureGoldRates",
                column: "TenantId",
                unique: true);

            // Every board heads with has, and a screen paired before the line existed could not have left it
            // out on purpose — so each gains it, as a newly paired one does (PriceScreenDefaults). The owner can
            // untick it like any other line.
            migrationBuilder.Sql(
                """
                UPDATE [PriceScreens]
                SET [VisibleAssets] = JSON_MODIFY([VisibleAssets], 'append $', 'PURE:GOLD')
                WHERE ISJSON([VisibleAssets]) = 1
                  AND NOT EXISTS (SELECT 1 FROM OPENJSON([VisibleAssets]) WHERE [value] = 'PURE:GOLD');
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE [PriceScreens]
                SET [VisibleAssets] = COALESCE(
                    (
                        SELECT '[' + STRING_AGG('"' + STRING_ESCAPE([value], 'json') + '"', ',')
                            WITHIN GROUP (ORDER BY CAST([key] AS int)) + ']'
                        FROM OPENJSON([VisibleAssets])
                        WHERE [value] <> 'PURE:GOLD'
                    ),
                    '[]'
                )
                WHERE ISJSON([VisibleAssets]) = 1
                  AND EXISTS (SELECT 1 FROM OPENJSON([VisibleAssets]) WHERE [value] = 'PURE:GOLD');
                """
            );

            migrationBuilder.DropTable(
                name: "TenantPureGoldRates");
        }
    }
}
