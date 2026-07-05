using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeAiStudioAssetRoleRequired : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Backfill legacy rows BEFORE tightening the column to NOT NULL. Assets produced before roles were
            // captured have Role = NULL; SQL Server rejects "ALTER COLUMN ... NOT NULL" while any NULL remains
            // (error 515), and the AlterColumn defaultValue below only seeds FUTURE inserts — it does not touch
            // existing rows. 0 = CompositionRole.Main (the generic hero presentation), the sensible default for a
            // frame whose purpose was never recorded. Runs first inside the migration's own transaction.
            migrationBuilder.Sql("UPDATE [AiStudioAssets] SET [Role] = 0 WHERE [Role] IS NULL;");

            migrationBuilder.AlterColumn<int>(
                name: "Role",
                table: "AiStudioAssets",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Role",
                table: "AiStudioAssets",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");
        }
    }
}
