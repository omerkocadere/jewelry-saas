using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemainingCollection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "RemainingCollection",
                table: "TrackedOrders",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            // Every WhatsApp order already paid by bank transfer (Channel 1, PaymentMethod 4) holds "nothing left to collect":
            // the whole amount was awaited by transfer. Backfilled before the CHECK, so no old row breaks it.
            migrationBuilder.Sql(
                "UPDATE [TrackedOrders] SET [RemainingCollection] = 0 WHERE [Channel] = 1 AND [PaymentMethod] = 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TrackedOrders_RemainingCollection",
                table: "TrackedOrders",
                sql: "([Channel] = 1 AND ISNULL([PaymentMethod], 0) = 4 AND [RemainingCollection] IS NOT NULL AND [RemainingCollection] >= 0 AND [RemainingCollection] <= [Total]) OR ((ISNULL([PaymentMethod], 0) <> 4 OR [Channel] <> 1) AND [RemainingCollection] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TrackedOrders_RemainingCollection",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "RemainingCollection",
                table: "TrackedOrders");
        }
    }
}
