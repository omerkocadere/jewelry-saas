using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoicing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InvoicingSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    LaborSharePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    PayFlexProtectedPassword = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PayFlexVerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AutoIssueEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AutoIssueSince = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AutoIssueCheckedUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AutoIssueHalt = table.Column<int>(type: "int", nullable: true),
                    AutoIssueHaltedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Carrier_TaxNumber = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    Carrier_Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    EArchivePrefix = table.Column<string>(type: "nchar(3)", fixedLength: true, maxLength: 3, nullable: true),
                    EInvoicePrefix = table.Column<string>(type: "nchar(3)", fixedLength: true, maxLength: 3, nullable: true),
                    PayFlexEnvironment = table.Column<int>(type: "int", nullable: true),
                    PayFlexInstitutionId = table.Column<long>(type: "bigint", nullable: true),
                    SenderAlias = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PayFlexUsername = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Seller_AddressLine = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Seller_City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Seller_District = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Seller_Email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Seller_Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Seller_TaxNumber = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    Seller_TaxOffice = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Seller_Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Seller_WebAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoicingSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OrderInvoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    ExternalOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OrderNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    BuyerIsCompany = table.Column<bool>(type: "bit", nullable: false),
                    Origin = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Attempt = table.Column<int>(type: "int", nullable: false),
                    TrackNumber = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    ReferenceNumber = table.Column<long>(type: "bigint", nullable: true),
                    ViewUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LaborSharePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    SpecialBase = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    VatAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ErrorMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PayFlexInstitutionId = table.Column<long>(type: "bigint", nullable: true),
                    AttemptedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CheckedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ChannelRecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    Carrier = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Items = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Seller = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderInvoices", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InvoicingSettings_TenantId",
                table: "InvoicingSettings",
                column: "TenantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_TenantId_Channel_ExternalOrderId_Mode",
                table: "OrderInvoices",
                columns: new[] { "TenantId", "Channel", "ExternalOrderId", "Mode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_TenantId_LiveNotRecorded",
                table: "OrderInvoices",
                column: "TenantId",
                filter: "[Status] = 3 AND [Mode] = 3 AND [ChannelRecordedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_TenantId_Mode_Created",
                table: "OrderInvoices",
                columns: new[] { "TenantId", "Mode", "Created" },
                filter: "[Status] IN (4, 5)");

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_TenantId_Status",
                table: "OrderInvoices",
                columns: new[] { "TenantId", "Status" },
                filter: "[Status] IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InvoicingSettings");

            migrationBuilder.DropTable(
                name: "OrderInvoices");
        }
    }
}
