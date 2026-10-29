using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackedOrderLastActivity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastActivityAt",
                table: "TrackedOrders",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // Every order already has its timeline: its latest step is its last activity. The order's own Created stands in
            // only for an order with no step, which no path writes.
            migrationBuilder.Sql(
                """
                UPDATE o SET LastActivityAt = COALESCE(
                    (SELECT MAX(e.At) FROM TrackedOrderEvents e WHERE e.TrackedOrderId = o.Id),
                    o.Created)
                FROM TrackedOrders o;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastActivityAt",
                table: "TrackedOrders");
        }
    }
}
