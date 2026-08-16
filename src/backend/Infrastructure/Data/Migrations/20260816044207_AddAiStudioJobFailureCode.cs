using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAiStudioJobFailureCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AiStudioJobs_Created",
                table: "AiStudioJobs");

            migrationBuilder.AddColumn<string>(
                name: "FailureCode",
                table: "AiStudioJobs",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioJobs_Created",
                table: "AiStudioJobs",
                column: "Created",
                filter: "[Status] <> 4 AND [Status] <> 5")
                .Annotation("SqlServer:Include", new[] { "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AiStudioJobs_Created",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "FailureCode",
                table: "AiStudioJobs");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioJobs_Created",
                table: "AiStudioJobs",
                column: "Created",
                filter: "[Status] <> 4 AND [Status] <> 5");
        }
    }
}
