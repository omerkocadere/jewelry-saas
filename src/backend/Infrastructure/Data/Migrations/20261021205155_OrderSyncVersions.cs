using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderSyncVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChannelChangedAt",
                table: "TrackedOrders",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CatalogAsked",
                table: "OrderTrackingSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RereadRequests",
                table: "OrderTrackingSettings",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChannelChangedAt",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CatalogAsked",
                table: "OrderTrackingSettings");

            migrationBuilder.DropColumn(
                name: "RereadRequests",
                table: "OrderTrackingSettings");
        }
    }
}
