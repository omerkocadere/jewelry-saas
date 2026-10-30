using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TrackedOrderCancelReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CancelNote",
                table: "TrackedOrders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "TrackedOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReasonChoices",
                table: "OrderTrackingSettings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[\"Müşteri vazgeçti\",\"Ödeme gelmedi\",\"Stokta yok\",\"Mükerrer sipariş\"]'");

            // Every order cancelled before a reason was asked for gets one the constraint below can hold: nobody wrote it.
            migrationBuilder.Sql("UPDATE [TrackedOrders] SET [CancelReason] = N'Neden kaydedilmemiş' WHERE [Status] = 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TrackedOrders_CancelReason",
                table: "TrackedOrders",
                sql: "([Status] = 4 AND [CancelReason] IS NOT NULL AND [CancelReason] <> N'') OR ([Status] <> 4 AND [CancelReason] IS NULL AND [CancelNote] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderTrackingSettings_CancelReasons",
                table: "OrderTrackingSettings",
                sql: "[CancelReasonChoices] <> N'[]'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TrackedOrders_CancelReason",
                table: "TrackedOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderTrackingSettings_CancelReasons",
                table: "OrderTrackingSettings");

            migrationBuilder.DropColumn(
                name: "CancelNote",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CancelReasonChoices",
                table: "OrderTrackingSettings");
        }
    }
}
