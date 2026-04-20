using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ExtractTenantSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Create the new TenantSettings table
            migrationBuilder.CreateTable(
                name: "TenantSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    AllowPublicProducts = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    PreferredCurrency = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    DefaultLabelType = table.Column<int>(type: "int", nullable: true),
                    DefaultLabelSheetSize = table.Column<int>(type: "int", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantSettings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TenantSettings_TenantId",
                table: "TenantSettings",
                column: "TenantId",
                unique: true
            );

            // 2. Migrate existing data from Tenants → TenantSettings
            migrationBuilder.Sql(
                """
                INSERT INTO [TenantSettings] ([AllowPublicProducts], [PreferredCurrency], [DefaultLabelType], [DefaultLabelSheetSize], [TenantId], [Created])
                SELECT [AllowPublicProducts], [PreferredCurrency], [DefaultLabelType], [DefaultLabelSheetSize], [Id], SYSDATETIMEOFFSET()
                FROM [Tenants]
                """
            );

            // 3. Drop the old columns from Tenants
            migrationBuilder.DropColumn(name: "AllowPublicProducts", table: "Tenants");

            migrationBuilder.DropColumn(name: "DefaultLabelSheetSize", table: "Tenants");

            migrationBuilder.DropColumn(name: "DefaultLabelType", table: "Tenants");

            migrationBuilder.DropColumn(name: "PreferredCurrency", table: "Tenants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 1. Re-add columns to Tenants
            migrationBuilder.AddColumn<bool>(
                name: "AllowPublicProducts",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: true
            );

            migrationBuilder.AddColumn<int>(
                name: "DefaultLabelSheetSize",
                table: "Tenants",
                type: "int",
                nullable: true
            );

            migrationBuilder.AddColumn<int>(name: "DefaultLabelType", table: "Tenants", type: "int", nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreferredCurrency",
                table: "Tenants",
                type: "int",
                nullable: false,
                defaultValue: 1
            );

            // 2. Migrate data back from TenantSettings → Tenants
            migrationBuilder.Sql(
                """
                UPDATE t
                SET t.[AllowPublicProducts] = s.[AllowPublicProducts],
                    t.[PreferredCurrency] = s.[PreferredCurrency],
                    t.[DefaultLabelType] = s.[DefaultLabelType],
                    t.[DefaultLabelSheetSize] = s.[DefaultLabelSheetSize]
                FROM [Tenants] t
                INNER JOIN [TenantSettings] s ON s.[TenantId] = t.[Id]
                """
            );

            // 3. Drop TenantSettings table
            migrationBuilder.DropTable(name: "TenantSettings");
        }
    }
}
