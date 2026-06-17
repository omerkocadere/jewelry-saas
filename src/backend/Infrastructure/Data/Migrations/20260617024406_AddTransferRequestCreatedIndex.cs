using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferRequestCreatedIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_TenantId_Created",
                table: "TransferRequests",
                columns: new[] { "TenantId", "Created" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_TenantId_Created",
                table: "TransferRequests");
        }
    }
}
