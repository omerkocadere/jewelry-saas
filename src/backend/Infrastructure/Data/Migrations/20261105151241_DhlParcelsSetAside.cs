using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DhlParcelsSetAside : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels");

            migrationBuilder.AddColumn<int>(
                name: "Dismissed",
                table: "DhlUploads",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels",
                sql: "([WaitReason] IS NULL AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (1, 4, 5) AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (2, 3) AND [WaitOrderId] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels");

            migrationBuilder.DropColumn(
                name: "Dismissed",
                table: "DhlUploads");

            // The old rule knows no set-aside parcel: those wait for an order again, as taking them back does.
            migrationBuilder.Sql("UPDATE [DhlParcels] SET [WaitReason] = 1 WHERE [WaitReason] = 5;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DhlParcels_Wait",
                table: "DhlParcels",
                sql: "([WaitReason] IS NULL AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (1, 4) AND [WaitOrderId] IS NULL) OR (ISNULL([WaitReason], 0) IN (2, 3) AND [WaitOrderId] IS NOT NULL)");
        }
    }
}
