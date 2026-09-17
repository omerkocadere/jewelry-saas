using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WIP5b_ManualMovementHasNoSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_ManualHasNoSource",
                table: "VaultMovements",
                sql: "([SourceKind] = 0 AND [SourceId] IS NULL) OR ([SourceKind] <> 0 AND [SourceId] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_ManualHasNoSource",
                table: "VaultMovements");
        }
    }
}
