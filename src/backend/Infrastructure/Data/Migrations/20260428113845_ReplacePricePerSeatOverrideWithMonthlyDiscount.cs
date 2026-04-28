using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReplacePricePerSeatOverrideWithMonthlyDiscount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Add new column with default 0 so existing rows are valid.
            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyDiscount",
                table: "Subscriptions",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m
            );

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyDiscountSnapshot",
                table: "SubscriptionPeriods",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m
            );

            // 2. Backfill from legacy PricePerSeatOverride: any negotiated per-seat
            //    discount becomes a flat per-month discount (PricePerSeat - Override) * SeatCount.
            //    Surcharges (override > plan price) are intentionally ignored — the new model
            //    cannot represent them. Operators must reapply such cases manually.
            migrationBuilder.Sql(
                @"
                UPDATE s
                SET s.[MonthlyDiscount] = (p.[PricePerSeat] - s.[PricePerSeatOverride]) * s.[SeatCount]
                FROM [Subscriptions] s
                INNER JOIN [SubscriptionPlans] p ON p.[Id] = s.[PlanId]
                WHERE s.[PricePerSeatOverride] IS NOT NULL
                  AND p.[PricePerSeat] > s.[PricePerSeatOverride];
            "
            );

            // 3. Drop legacy column once data has been migrated.
            migrationBuilder.DropColumn(name: "PricePerSeatOverride", table: "Subscriptions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MonthlyDiscount", table: "Subscriptions");

            migrationBuilder.DropColumn(name: "MonthlyDiscountSnapshot", table: "SubscriptionPeriods");

            migrationBuilder.AddColumn<decimal>(
                name: "PricePerSeatOverride",
                table: "Subscriptions",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true
            );
        }
    }
}
