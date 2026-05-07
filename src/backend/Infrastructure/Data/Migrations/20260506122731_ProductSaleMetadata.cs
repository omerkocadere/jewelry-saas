using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProductSaleMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(name: "SoldAt", table: "Products", type: "datetime2", nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SoldByUserFullName",
                table: "Products",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true
            );

            migrationBuilder.AddColumn<int>(name: "SoldByUserId", table: "Products", type: "int", nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoldCurrencyCode",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<decimal>(
                name: "SoldPrice",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true
            );

            migrationBuilder.CreateIndex(name: "IX_Products_SoldByUserId", table: "Products", column: "SoldByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products",
                columns: new[] { "TenantId", "SoldAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldByUserId",
                table: "Products",
                columns: new[] { "TenantId", "SoldByUserId" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Products_AspNetUsers_SoldByUserId",
                table: "Products",
                column: "SoldByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_Products_AspNetUsers_SoldByUserId", table: "Products");

            migrationBuilder.DropIndex(name: "IX_Products_SoldByUserId", table: "Products");

            migrationBuilder.DropIndex(name: "IX_Products_TenantId_SoldAt", table: "Products");

            migrationBuilder.DropIndex(name: "IX_Products_TenantId_SoldByUserId", table: "Products");

            migrationBuilder.DropColumn(name: "SoldAt", table: "Products");

            migrationBuilder.DropColumn(name: "SoldByUserFullName", table: "Products");

            migrationBuilder.DropColumn(name: "SoldByUserId", table: "Products");

            migrationBuilder.DropColumn(name: "SoldCurrencyCode", table: "Products");

            migrationBuilder.DropColumn(name: "SoldPrice", table: "Products");
        }
    }
}
