using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class VaultMovementAssetIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "Quantity" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");
        }
    }
}
