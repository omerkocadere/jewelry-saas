using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RetireRemovedCreativeDirections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // These three keys were dropped from the catalog. The seeder used to delete them on every startup,
            // which made a one-time cleanup a permanent rule: after launch it would silently delete any
            // direction someone later added under one of these names. A cleanup runs once, so it belongs here.
            //
            // Safe to hard-delete: CreativeDirectionKey is stored on jobs and assets as a plain string, not an
            // FK, so nothing cascades. A job still naming one of these degrades to the hidden "auto" row in
            // AiStudioJobRunner, which is what that fallback is for.
            migrationBuilder.Sql(
                "DELETE FROM CreativeDirections WHERE [Key] IN ('clean-studio', 'soft-romantic', 'gift-celebration');"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately empty: the rows' content lived in the seeder catalog, which no longer carries these
            // keys, so there is nothing to restore them from.
        }
    }
}
