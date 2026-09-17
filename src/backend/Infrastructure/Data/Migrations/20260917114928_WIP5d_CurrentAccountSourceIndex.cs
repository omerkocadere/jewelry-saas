using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WIP5d_CurrentAccountSourceIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountEntries_TenantId_SourceKind_SourceId",
                table: "CurrentAccountEntries");

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_SourceKind_SourceId",
                table: "CurrentAccountEntries",
                columns: new[] { "SourceKind", "SourceId" },
                filter: "[SourceId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountEntries_SourceKind_SourceId",
                table: "CurrentAccountEntries");

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_TenantId_SourceKind_SourceId",
                table: "CurrentAccountEntries",
                columns: new[] { "TenantId", "SourceKind", "SourceId" },
                filter: "[SourceId] IS NOT NULL");
        }
    }
}
