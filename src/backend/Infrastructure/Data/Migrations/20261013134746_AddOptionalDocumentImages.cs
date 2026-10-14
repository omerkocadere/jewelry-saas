using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOptionalDocumentImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "DocumentBack",
                table: "IdentityVerifications",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DocumentBackContentType",
                table: "IdentityVerifications",
                type: "varchar(50)",
                unicode: false,
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "DocumentFront",
                table: "IdentityVerifications",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DocumentFrontContentType",
                table: "IdentityVerifications",
                type: "varchar(50)",
                unicode: false,
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DocumentBack",
                table: "IdentityVerifications");

            migrationBuilder.DropColumn(
                name: "DocumentBackContentType",
                table: "IdentityVerifications");

            migrationBuilder.DropColumn(
                name: "DocumentFront",
                table: "IdentityVerifications");

            migrationBuilder.DropColumn(
                name: "DocumentFrontContentType",
                table: "IdentityVerifications");
        }
    }
}
