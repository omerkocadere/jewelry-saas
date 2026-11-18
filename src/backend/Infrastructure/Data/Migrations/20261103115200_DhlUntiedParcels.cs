using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DhlUntiedParcels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels",
                sql: "([WaitReason] IS NULL AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (1, 4) AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (2, 3) AND [WaitOrderId] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels");

            // Without the reason, a parcel a person untied still waits beside no order: as "no order", the narrower
            // constraint's one such reason — so it can go back on.
            migrationBuilder.Sql("UPDATE [DhlParcels] SET [WaitReason] = 1 WHERE [WaitReason] = 4;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels",
                sql: "([WaitReason] IS NULL AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) = 1 AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (2, 3) AND [WaitOrderId] IS NOT NULL)");
        }
    }
}
