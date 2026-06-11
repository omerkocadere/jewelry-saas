using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveTransferRequestRequestedByUserId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RequestedByUserId",
                table: "TransferRequests");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rollback restores the column as nullable — original requester data is lost.
            // A NOT NULL default of 0 would silently create invalid user ID references.
            migrationBuilder.AddColumn<int>(
                name: "RequestedByUserId",
                table: "TransferRequests",
                type: "int",
                nullable: true);
        }
    }
}
