using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FlipPaymentPeriodRelationship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Step 1: Add new FK column on Payments side
            migrationBuilder.AddColumn<int>(
                name: "SubscriptionPeriodId",
                table: "Payments",
                type: "int",
                nullable: true
            );

            // Step 2: Migrate existing data — copy SubscriptionPeriod.PaymentId → Payment.SubscriptionPeriodId
            migrationBuilder.Sql(
                """
                UPDATE p
                SET p.SubscriptionPeriodId = sp.Id
                FROM Payments p
                INNER JOIN SubscriptionPeriods sp ON sp.PaymentId = p.Id
                """
            );

            // Step 3: Drop old FK and indexes from SubscriptionPeriods
            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionPeriods_Payments_PaymentId",
                table: "SubscriptionPeriods"
            );

            migrationBuilder.DropIndex(name: "IX_SubscriptionPeriods_PaymentId", table: "SubscriptionPeriods");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionPeriods_SubscriptionId_PaymentId_PeriodEnd",
                table: "SubscriptionPeriods"
            );

            // Step 4: Remove old column
            migrationBuilder.DropColumn(name: "PaymentId", table: "SubscriptionPeriods");

            // Step 5: Create new indexes and FK
            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriods_SubscriptionId_PeriodEnd",
                table: "SubscriptionPeriods",
                columns: new[] { "SubscriptionId", "PeriodEnd" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_Payments_SubscriptionPeriodId",
                table: "Payments",
                column: "SubscriptionPeriodId"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_SubscriptionPeriods_SubscriptionPeriodId",
                table: "Payments",
                column: "SubscriptionPeriodId",
                principalTable: "SubscriptionPeriods",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Payments_SubscriptionPeriods_SubscriptionPeriodId",
                table: "Payments"
            );

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionPeriods_SubscriptionId_PeriodEnd",
                table: "SubscriptionPeriods"
            );

            migrationBuilder.DropIndex(name: "IX_Payments_SubscriptionPeriodId", table: "Payments");

            migrationBuilder.DropColumn(name: "SubscriptionPeriodId", table: "Payments");

            migrationBuilder.AddColumn<int>(
                name: "PaymentId",
                table: "SubscriptionPeriods",
                type: "int",
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriods_PaymentId",
                table: "SubscriptionPeriods",
                column: "PaymentId",
                unique: true,
                filter: "[PaymentId] IS NOT NULL"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriods_SubscriptionId_PaymentId_PeriodEnd",
                table: "SubscriptionPeriods",
                columns: new[] { "SubscriptionId", "PaymentId", "PeriodEnd" }
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionPeriods_Payments_PaymentId",
                table: "SubscriptionPeriods",
                column: "PaymentId",
                principalTable: "Payments",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull
            );
        }
    }
}
