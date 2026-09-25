using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ShopFineRateDay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "Day",
                table: "TenantFineRates",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            // Each existing figure is for the day it was last set, on the shop's clock (Turkey has kept
            // UTC+3 all year since 2016). Every one of them is older than today, so they stop counting at
            // once — which is the rule: a figure is for the day it was set.
            migrationBuilder.Sql(
                "UPDATE [TenantFineRates] SET [Day] = CAST(SWITCHOFFSET(COALESCE([LastModified], [Created]), '+03:00') AS date);"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Day",
                table: "TenantFineRates");
        }
    }
}
