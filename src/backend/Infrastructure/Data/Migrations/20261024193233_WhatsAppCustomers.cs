using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppCustomers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CustomerId",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WhatsAppCustomers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    District = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    AddressLine = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    AddressAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Key = table.Column<string>(type: "nvarchar(231)", maxLength: 231, nullable: false),
                    SearchKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PhoneSearchKey = table.Column<string>(type: "nvarchar(61)", maxLength: 61, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppCustomers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_CustomerId",
                table: "TrackedOrders",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppCustomers_TenantId_Key",
                table: "WhatsAppCustomers",
                columns: new[] { "TenantId", "Key" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_WhatsAppCustomers_CustomerId",
                table: "TrackedOrders",
                column: "CustomerId",
                principalTable: "WhatsAppCustomers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_WhatsAppCustomers_CustomerId",
                table: "TrackedOrders");

            migrationBuilder.DropTable(
                name: "WhatsAppCustomers");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_CustomerId",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "TrackedOrders");
        }
    }
}
