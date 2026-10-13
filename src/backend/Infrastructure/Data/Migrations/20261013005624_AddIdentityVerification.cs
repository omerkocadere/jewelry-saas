using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIdentityVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_TenantId_CounterpartyId",
                table: "SaleDocuments");

            migrationBuilder.AddColumn<decimal>(
                name: "IdentificationAmountTry",
                table: "SaleDocuments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "IdentificationSide",
                table: "SaleDocuments",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "IdentificationThresholdTry",
                table: "SaleDocuments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "IdentityVerificationId",
                table: "SaleDocuments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LinkedAnswer",
                table: "SaleDocuments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "IdentificationAmountTry",
                table: "CurrentAccountEntries",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IdentityVerificationId",
                table: "CurrentAccountEntries",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LinkedAnswer",
                table: "CurrentAccountEntries",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActivitySubject",
                table: "Counterparties",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Identity_BirthDate",
                table: "Counterparties",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Identity_BirthPlace",
                table: "Counterparties",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Identity_DocumentNumber",
                table: "Counterparties",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Identity_DocumentType",
                table: "Counterparties",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Identity_IsForeignNational",
                table: "Counterparties",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Identity_Nationality",
                table: "Counterparties",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Identity_Occupation",
                table: "Counterparties",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Representative_Address",
                table: "Counterparties",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Representative_Details_BirthDate",
                table: "Counterparties",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Representative_Details_BirthPlace",
                table: "Counterparties",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Representative_Details_DocumentNumber",
                table: "Counterparties",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Representative_Details_DocumentType",
                table: "Counterparties",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Representative_Details_IsForeignNational",
                table: "Counterparties",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Representative_Details_Nationality",
                table: "Counterparties",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Representative_Details_Occupation",
                table: "Counterparties",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Representative_FullName",
                table: "Counterparties",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Representative_NationalId",
                table: "Counterparties",
                type: "nvarchar(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TradeRegistryNumber",
                table: "Counterparties",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IdentityVerifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    CounterpartyId = table.Column<int>(type: "int", nullable: false),
                    Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    Evidence = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    EvidenceContentType = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    DisclosureVersion = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    VerifiedByUserId = table.Column<int>(type: "int", nullable: false),
                    VerifiedByFullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SaleDocumentId = table.Column<int>(type: "int", nullable: true),
                    CurrentAccountEntryId = table.Column<int>(type: "int", nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityVerifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IdentityVerifications_Counterparties_CounterpartyId",
                        column: x => x.CounterpartyId,
                        principalTable: "Counterparties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_IdentityVerificationId",
                table: "SaleDocuments",
                column: "IdentityVerificationId");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_CounterpartyId_OccurredAt",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "CounterpartyId", "OccurredAt" },
                filter: "[CounterpartyId] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "Status", "IdentificationSide", "IdentificationAmountTry", "IdentityVerificationId", "DocumentNo" });

            migrationBuilder.CreateIndex(
                name: "IX_CurrentAccountEntries_IdentityVerificationId",
                table: "CurrentAccountEntries",
                column: "IdentityVerificationId");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityVerifications_CounterpartyId",
                table: "IdentityVerifications",
                column: "CounterpartyId");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityVerifications_TenantId_CounterpartyId_VerifiedAt",
                table: "IdentityVerifications",
                columns: new[] { "TenantId", "CounterpartyId", "VerifiedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_CurrentAccountEntries_IdentityVerifications_IdentityVerificationId",
                table: "CurrentAccountEntries",
                column: "IdentityVerificationId",
                principalTable: "IdentityVerifications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocuments_IdentityVerifications_IdentityVerificationId",
                table: "SaleDocuments",
                column: "IdentityVerificationId",
                principalTable: "IdentityVerifications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CurrentAccountEntries_IdentityVerifications_IdentityVerificationId",
                table: "CurrentAccountEntries");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocuments_IdentityVerifications_IdentityVerificationId",
                table: "SaleDocuments");

            migrationBuilder.DropTable(
                name: "IdentityVerifications");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_IdentityVerificationId",
                table: "SaleDocuments");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_TenantId_CounterpartyId_OccurredAt",
                table: "SaleDocuments");

            migrationBuilder.DropIndex(
                name: "IX_CurrentAccountEntries_IdentityVerificationId",
                table: "CurrentAccountEntries");

            migrationBuilder.DropColumn(
                name: "IdentificationAmountTry",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "IdentificationSide",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "IdentificationThresholdTry",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "IdentityVerificationId",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "LinkedAnswer",
                table: "SaleDocuments");

            migrationBuilder.DropColumn(
                name: "IdentificationAmountTry",
                table: "CurrentAccountEntries");

            migrationBuilder.DropColumn(
                name: "IdentityVerificationId",
                table: "CurrentAccountEntries");

            migrationBuilder.DropColumn(
                name: "LinkedAnswer",
                table: "CurrentAccountEntries");

            migrationBuilder.DropColumn(
                name: "ActivitySubject",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Identity_BirthDate",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Identity_BirthPlace",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Identity_DocumentNumber",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Identity_DocumentType",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Identity_IsForeignNational",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Identity_Nationality",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Identity_Occupation",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Address",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Details_BirthDate",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Details_BirthPlace",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Details_DocumentNumber",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Details_DocumentType",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Details_IsForeignNational",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Details_Nationality",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_Details_Occupation",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_FullName",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "Representative_NationalId",
                table: "Counterparties");

            migrationBuilder.DropColumn(
                name: "TradeRegistryNumber",
                table: "Counterparties");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_CounterpartyId",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "CounterpartyId" },
                filter: "[CounterpartyId] IS NOT NULL");
        }
    }
}
