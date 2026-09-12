using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WidenVaultMovementDateIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt",
                table: "VaultMovements");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "Kind", "Currency", "Purity", "GoldCoinId", "Quantity" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_OccurredAt",
                table: "VaultMovements",
                columns: new[] { "VaultId", "OccurredAt" });
        }
    }
}
