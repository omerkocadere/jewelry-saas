using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DhlParcels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CarrierStatusAt",
                table: "TrackedOrders",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CarrierStatusText",
                table: "TrackedOrders",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CarrierStep",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DhlParcelId",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DhlParcels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    TrackingNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ShippedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    RecipientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DoorAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    StatusText = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ShortStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DeliveredOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnStartedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Source = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Step = table.Column<int>(type: "int", nullable: false),
                    SeenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    WaitReason = table.Column<int>(type: "int", nullable: true),
                    WaitOrderId = table.Column<int>(type: "int", nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DhlParcels", x => x.Id);
                    table.UniqueConstraint("AK_DhlParcels_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_DhlParcels_TrackingNumber", "[TrackingNumber] <> N''");
                    table.CheckConstraint("CK_DhlParcels_Wait", "([WaitReason] IS NULL AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) = 1 AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (2, 3) AND [WaitOrderId] IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "DhlUploads",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Rows = table.Column<int>(type: "int", nullable: false),
                    Tied = table.Column<int>(type: "int", nullable: false),
                    Updated = table.Column<int>(type: "int", nullable: false),
                    Waiting = table.Column<int>(type: "int", nullable: false),
                    Skipped = table.Column<int>(type: "int", nullable: false),
                    LastRefusedShipDay = table.Column<DateOnly>(type: "date", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DhlUploads", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_CarrierStep",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CarrierStep" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_DhlParcelId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "DhlParcelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TrackedOrders_DhlParcel",
                table: "TrackedOrders",
                sql: "([DhlParcelId] IS NULL AND [CarrierStep] IS NULL AND [CarrierStatusText] IS NULL AND [CarrierStatusAt] IS NULL) OR ([DhlParcelId] IS NOT NULL AND [CarrierStep] IS NOT NULL AND [CarrierStatusAt] IS NOT NULL AND [TrackingNumber] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_DhlParcels_TenantId_TrackingNumber",
                table: "DhlParcels",
                columns: new[] { "TenantId", "TrackingNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DhlParcels_TenantId_WaitReason_ShippedOn",
                table: "DhlParcels",
                columns: new[] { "TenantId", "WaitReason", "ShippedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_DhlUploads_TenantId",
                table: "DhlUploads",
                column: "TenantId");

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_DhlParcels_TenantId_DhlParcelId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "DhlParcelId" },
                principalTable: "DhlParcels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_DhlParcels_TenantId_DhlParcelId",
                table: "TrackedOrders");

            migrationBuilder.DropTable(
                name: "DhlParcels");

            migrationBuilder.DropTable(
                name: "DhlUploads");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_CarrierStep",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_DhlParcelId",
                table: "TrackedOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TrackedOrders_DhlParcel",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CarrierStatusAt",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CarrierStatusText",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CarrierStep",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "DhlParcelId",
                table: "TrackedOrders");
        }
    }
}
