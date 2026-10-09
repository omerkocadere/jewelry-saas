using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class VaultHistoryByPersonAndBalance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_ActorId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "ActorId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "VaultTransactionId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "VaultTransactionId", "MovementType", "Quantity", "TenantId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_ActorId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.DropIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements");

            migrationBuilder.CreateIndex(
                name: "IX_VaultMovements_VaultId_Kind_Currency_Purity_GoldCoinId_OccurredAt_Id",
                table: "VaultMovements",
                columns: new[] { "VaultId", "Kind", "Currency", "Purity", "GoldCoinId", "OccurredAt", "Id" })
                .Annotation("SqlServer:Include", new[] { "VaultTransactionId", "MovementType", "TenantId" });
        }
    }
}
