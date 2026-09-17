using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WIP5_VaultTransactionIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "SourceKind", "SourceId", "MovementType", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "SourceId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_SourceKind_SourceId_OccurredAt",
                table: "VaultMovements",
                columns: new[] { "VaultId", "SourceKind", "SourceId", "OccurredAt" })
                .Annotation("SqlServer:Include", new[] { "MovementType", "Kind", "Currency", "Purity", "GoldCoinId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments",
                columns: new[] { "VaultId", "OccurredAt" })
                .Annotation("SqlServer:Include", new[] { "TenantId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_SourceKind_SourceId_OccurredAt",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "Quantity" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "Kind", "Currency", "Purity", "GoldCoinId", "Quantity" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_VaultId_OccurredAt",
                table: "SaleDocuments",
                columns: new[] { "VaultId", "OccurredAt" });
        }
    }
}
