using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderMarkAndDuplicates : Migration
    {
        /// <summary>
        /// The mark "Güncellendi" moves from the piece to the order: each order takes the earliest mark any of its pieces
        /// carried, and an order with no marked piece stays unmarked. The tables are parameters so a test runs this on temp
        /// tables of the old shape — the test database is created from the current model, already past this migration.
        /// </summary>
        internal static string CarryPieceMarksSql(string orders, string lines) =>
            $"UPDATE o SET MarkedUpdatedAt = (SELECT MIN(l.MarkedUpdatedAt) FROM {lines} l WHERE l.TrackedOrderId = o.Id) FROM {orders} o";

        /// <summary>
        /// ikas's own status, for the web orders already stored: until this migration only the sync set a web order's
        /// status, so the status it holds is ikas's. Left empty, every web order ikas cancelled before would read "still to
        /// cancel in ikas" — the sync reads again only the orders ikas changed since its last turn. A WhatsApp order has no
        /// ikas status and stays null. The table is a parameter for the same reason as <see cref="CarryPieceMarksSql"/>'s.
        /// </summary>
        internal static string ChannelStatusFromStatusSql(string orders) =>
            $"UPDATE {orders} SET ChannelStatus = Status WHERE ExternalOrderId IS NOT NULL";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ChannelStatus",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DuplicateDismissedAt",
                table: "TrackedOrders",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MarkedUpdatedAt",
                table: "TrackedOrders",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DuplicateWindowDays",
                table: "OrderTrackingSettings",
                type: "int",
                nullable: false,
                defaultValue: 10);

            // Before the pieces' column goes: the marks they carry are read into the orders. Inside EXEC: an idempotent
            // script — how PROD gets its migrations — holds every step in one batch, and a statement naming the column
            // added just above is refused at compile time (Msg 207) unless it is compiled when it runs. The N'…' wrap holds
            // only while the SQL has no single quote: one added to either step's SQL must be doubled here.
            migrationBuilder.Sql($"EXEC(N'{CarryPieceMarksSql("[TrackedOrders]", "[TrackedOrderLines]")}')");
            // ikas's own status for the web orders already stored, wrapped the same way: ChannelStatus is new in this batch.
            migrationBuilder.Sql($"EXEC(N'{ChannelStatusFromStatusSql("[TrackedOrders]")}')");

            migrationBuilder.DropColumn(
                name: "MarkedUpdatedAt",
                table: "TrackedOrderLines");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The pieces' marks are not rebuilt from the orders': a marked order's pieces come back unmarked.
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MarkedUpdatedAt",
                table: "TrackedOrderLines",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.DropColumn(
                name: "ChannelStatus",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "DuplicateDismissedAt",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "MarkedUpdatedAt",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "DuplicateWindowDays",
                table: "OrderTrackingSettings");
        }
    }
}
