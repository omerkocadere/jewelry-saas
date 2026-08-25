using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVaultTransfersAndCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VaultTransferApprovalMode",
                table: "TenantSettings",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.CreateTable(
                name: "VaultCounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    VaultId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosedByUserId = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VaultCounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VaultCounts_Vaults_VaultId",
                        column: x => x.VaultId,
                        principalTable: "Vaults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VaultTransfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    SourceVaultId = table.Column<int>(type: "int", nullable: false),
                    TargetVaultId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReviewedByUserId = table.Column<int>(type: "int", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VaultTransfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VaultTransfers_Vaults_SourceVaultId",
                        column: x => x.SourceVaultId,
                        principalTable: "Vaults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VaultTransfers_Vaults_TargetVaultId",
                        column: x => x.TargetVaultId,
                        principalTable: "Vaults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VaultCountLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    VaultCountId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Currency = table.Column<int>(type: "int", nullable: true),
                    Purity = table.Column<int>(type: "int", nullable: true),
                    GoldCoinId = table.Column<int>(type: "int", nullable: true),
                    ExpectedQuantity = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CountedQuantity = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    AppliedDifference = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VaultCountLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VaultCountLines_VaultCounts_VaultCountId",
                        column: x => x.VaultCountId,
                        principalTable: "VaultCounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VaultTransferItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    VaultTransferId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Currency = table.Column<int>(type: "int", nullable: true),
                    Purity = table.Column<int>(type: "int", nullable: true),
                    GoldCoinId = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VaultTransferItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VaultTransferItems_VaultTransfers_VaultTransferId",
                        column: x => x.VaultTransferId,
                        principalTable: "VaultTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VaultCountLines_TenantId",
                table: "VaultCountLines",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_VaultCountLines_VaultCountId_Kind_Currency_Purity_GoldCoinId",
                table: "VaultCountLines",
                columns: new[] { "VaultCountId", "Kind", "Currency", "Purity", "GoldCoinId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VaultCounts_TenantId",
                table: "VaultCounts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_VaultCounts_VaultId",
                table: "VaultCounts",
                column: "VaultId",
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_VaultCounts_VaultId_StartedAt",
                table: "VaultCounts",
                columns: new[] { "VaultId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransferItems_TenantId",
                table: "VaultTransferItems",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransferItems_VaultTransferId_Kind_Currency_Purity_GoldCoinId",
                table: "VaultTransferItems",
                columns: new[] { "VaultTransferId", "Kind", "Currency", "Purity", "GoldCoinId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransfers_SourceVaultId_OccurredAt",
                table: "VaultTransfers",
                columns: new[] { "SourceVaultId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransfers_TargetVaultId_Status",
                table: "VaultTransfers",
                columns: new[] { "TargetVaultId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_VaultTransfers_TenantId",
                table: "VaultTransfers",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VaultCountLines");

            migrationBuilder.DropTable(
                name: "VaultTransferItems");

            migrationBuilder.DropTable(
                name: "VaultCounts");

            migrationBuilder.DropTable(
                name: "VaultTransfers");

            migrationBuilder.DropColumn(
                name: "VaultTransferApprovalMode",
                table: "TenantSettings");
        }
    }
}
