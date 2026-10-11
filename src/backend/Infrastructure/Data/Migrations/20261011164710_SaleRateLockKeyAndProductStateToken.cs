using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SaleRateLockKeyAndProductStateToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RateLockId",
                table: "SaleDocuments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_RateLockId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "RateLockId" },
                unique: true,
                filter: "[RateLockId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_TenantId_RateLockId",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "RateLockId",
                table: "SaleDocuments");
        }
    }
}
