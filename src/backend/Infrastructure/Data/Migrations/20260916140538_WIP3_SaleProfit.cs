using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WIP3_SaleProfit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(
                name: "CostPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "DrawerProfitPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "FinenessSurplusPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "ItemProfitPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "RealizedPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "TargetPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "TenderProfitPureGold",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "UncostedLineCount",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "CostPureGoldGrams",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "RealizedPureGoldGrams",
                table: "SaleDocumentItems");

            // Dropped rather than renamed, though the scaffolder guessed renames: a label target is not
            // a has value, and the old tender figure was the typed amount over the gold rate rather
            // than what actually landed. Every existing fiş is marked uncomputed below, so nothing
            // is carried over.
            migrationBuilder.DropColumn(
                name: "PureGoldValue",
                table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(
                name: "TargetPureGoldGrams",
                table: "SaleDocumentItems");

            migrationBuilder.AddColumn<decimal>(
                name: "FineValue",
                table: "SaleDocumentTenders",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FineValue",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CurrentAccountFineValue",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsProfitUncomputed",
                table: "SaleDocuments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Every fiş written before this model carries none of the legs' has values, so none of them
            // has a profit figure — said out loud rather than left reading as zero.
            migrationBuilder.Sql("UPDATE [SaleDocuments] SET [IsProfitUncomputed] = 1;");

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "SaleDocuments",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "PureSilverRate",
                table: "SaleDocuments",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CostAmount",
                table: "SaleDocumentItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CostCurrency",
                table: "SaleDocumentItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Profit",
                table: "SaleDocumentItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SaleDocumentProfits",
                columns: table => new
                {
                    Unit = table.Column<int>(type: "int", nullable: false),
                    SaleDocumentId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaleDocumentProfits", x => new { x.SaleDocumentId, x.Unit });
                    table.ForeignKey(
                        name: "FK_SaleDocumentProfits_SaleDocuments_SaleDocumentId",
                        column: x => x.SaleDocumentId,
                        principalTable: "SaleDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SaleDocumentProfits");

            migrationBuilder.DropColumn(
                name: "CurrentAccountFineValue",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "IsProfitUncomputed",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "PureSilverRate",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "CostAmount",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "CostCurrency",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "Profit",
                table: "SaleDocumentItems");

            migrationBuilder.DropColumn(
                name: "FineValue",
                table: "SaleDocumentTenders");

            migrationBuilder.DropColumn(
                name: "FineValue",
                table: "SaleDocumentItems");

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldValue",
                table: "SaleDocumentTenders",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TargetPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentTenders",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CostPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "DrawerProfitPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FinenessSurplusPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ItemProfitPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "RealizedPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TargetPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "TenderProfitPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<short>(
                name: "UncostedLineCount",
                table: "SaleDocuments",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0);

            migrationBuilder.AddColumn<decimal>(
                name: "CostPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ProfitPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RealizedPureGoldGrams",
                table: "SaleDocumentItems",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);
        }
    }
}
