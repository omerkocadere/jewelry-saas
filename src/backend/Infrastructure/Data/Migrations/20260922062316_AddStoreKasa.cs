using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Every store gets its own kasa — the drawer everyone in the store works and every picker starts
    /// on — and the stores already there get theirs now.
    /// </summary>
    /// <remarks>
    /// <para><b>A new kasa per store, never an existing drawer promoted.</b> Promoting one would hand
    /// every seller in the store a drawer the admin may have assigned to one person on purpose. A new,
    /// empty kasa changes nothing that exists; the shop closes it if it has no use for it.</para>
    ///
    /// <para><b>Named "{store} Kasası", in Turkish.</b> A migration has no request culture to translate
    /// with, so it uses the product's own language; the shop renames it like any drawer, and new stores
    /// get the name in their admin's language from <c>StoreKasa</c>. Two stores that would produce the
    /// same name — or a name a drawer already carries — fall back to the store id, so the tenant's
    /// unique name index cannot stop the deploy.</para>
    /// </remarks>
    public partial class AddStoreKasa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsStoreDefault",
                table: "Vaults",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // 93 + " Kasası" is the 100 the column holds; the fallback keeps 80 for the id to fit.
            migrationBuilder.Sql(
                """
                WITH Wanted AS (
                    SELECT s.[TenantId], s.[Id] AS [StoreId], RTRIM(LEFT(s.[Name], 93)) + N' Kasası' AS [Name]
                    FROM [Stores] s
                    WHERE s.[IsDeleted] = 0
                ),
                Ranked AS (
                    SELECT w.[TenantId], w.[StoreId], w.[Name],
                           ROW_NUMBER() OVER (PARTITION BY w.[TenantId], w.[Name] ORDER BY w.[StoreId]) AS [Nth],
                           CASE WHEN EXISTS (
                               SELECT 1 FROM [Vaults] v
                               WHERE v.[TenantId] = w.[TenantId] AND v.[IsDeleted] = 0 AND v.[Name] = w.[Name]
                           ) THEN 1 ELSE 0 END AS [Taken]
                    FROM Wanted w
                )
                INSERT INTO [Vaults] ([TenantId], [Kind], [StoreId], [Name], [IsActive], [IsStoreDefault], [IsDeleted], [Created])
                SELECT r.[TenantId], 1, r.[StoreId],
                       CASE WHEN r.[Nth] = 1 AND r.[Taken] = 0 THEN r.[Name]
                            ELSE RTRIM(LEFT(r.[Name], 80)) + N' (' + CAST(r.[StoreId] AS nvarchar(10)) + N')'
                       END,
                       1, 1, 0, SYSUTCDATETIME()
                FROM Ranked r;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Vaults_StoreDefault",
                table: "Vaults",
                columns: new[] { "TenantId", "StoreId" },
                unique: true,
                filter: "[IsStoreDefault] = 1 AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        /// <remarks>
        /// The kasas opened above stay, as ordinary drawers: by the time anyone rolls back they may hold
        /// money and carry history, and deleting a drawer with either is what every other path refuses.
        /// </remarks>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vaults_StoreDefault",
                table: "Vaults");

            migrationBuilder.DropColumn(
                name: "IsStoreDefault",
                table: "Vaults");
        }
    }
}
