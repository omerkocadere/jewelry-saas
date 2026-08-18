using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RetireDuplicateAiStudioChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Channel 4 and 5 (Ecommerce, Magazine) are deleted from AiStudioChannel. They were exact duplicates
            // of Square (2) and InstagramFeed (0) — same size, tier and price — so remapping loses nothing. It
            // has to happen here because AiStudioChannels.Definition throws on a value it cannot resolve.
            // Data only; the column stays an int.
            migrationBuilder.Sql("UPDATE AiStudioJobs SET Channel = 2 WHERE Channel = 4;");
            migrationBuilder.Sql("UPDATE AiStudioJobs SET Channel = 0 WHERE Channel = 5;");
            migrationBuilder.Sql("UPDATE AiStudioAssets SET Channel = 2 WHERE Channel = 4;");
            migrationBuilder.Sql("UPDATE AiStudioAssets SET Channel = 0 WHERE Channel = 5;");
            migrationBuilder.Sql("UPDATE AiStudioInspirations SET Channel = 2 WHERE Channel = 4;");
            migrationBuilder.Sql("UPDATE AiStudioInspirations SET Channel = 0 WHERE Channel = 5;");
            // AiStudioAssetEvents snapshots the channel too, and it is the table the Channel-dimension stats
            // group on. Missing it here would leave GetAiStudioLikeStatsQuery emitting the raw "4" and "5" as
            // bucket labels — there is no enum member left to name them.
            migrationBuilder.Sql("UPDATE AiStudioAssetEvents SET Channel = 2 WHERE Channel = 4;");
            migrationBuilder.Sql("UPDATE AiStudioAssetEvents SET Channel = 0 WHERE Channel = 5;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Deliberately empty: which rows held 4 or 5 is recorded nowhere, and since the values were
            // duplicates there is nothing to restore them to that differs from where they are now.
        }
    }
}
