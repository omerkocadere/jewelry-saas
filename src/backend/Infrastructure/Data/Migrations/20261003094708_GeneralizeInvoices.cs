using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class GeneralizeInvoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderInvoices");

            migrationBuilder.RenameColumn(
                name: "EArchivePrefix",
                table: "InvoicingSettings",
                newName: "OnlineEArchivePrefix");

            migrationBuilder.AddColumn<string>(
                name: "CounterEArchivePrefix",
                table: "InvoicingSettings",
                type: "nchar(3)",
                fixedLength: true,
                maxLength: 3,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Invoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: true),
                    ExternalOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    SaleDocumentId = table.Column<int>(type: "int", nullable: true),
                    SourceNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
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
                    Scheme = table.Column<int>(type: "int", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LaborSharePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    VatPercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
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
                    table.PrimaryKey("PK_Invoices", x => x.Id);
                    table.CheckConstraint("CK_Invoices_OneSource", "([SaleDocumentId] IS NOT NULL AND [ExternalOrderId] IS NULL AND [Channel] IS NULL) OR ([SaleDocumentId] IS NULL AND [ExternalOrderId] IS NOT NULL AND [Channel] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Invoices_SaleDocuments_SaleDocumentId",
                        column: x => x.SaleDocumentId,
                        principalTable: "SaleDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_SaleDocumentId",
                table: "Invoices",
                column: "SaleDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId",
                table: "Invoices",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_Channel_ExternalOrderId_Mode",
                table: "Invoices",
                columns: new[] { "TenantId", "Channel", "ExternalOrderId", "Mode" },
                unique: true,
                filter: "[ExternalOrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_LiveNotRecorded",
                table: "Invoices",
                column: "TenantId",
                filter: "[Status] = 3 AND [Mode] = 3 AND [ChannelRecordedAt] IS NULL AND [ExternalOrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_Mode_Created",
                table: "Invoices",
                columns: new[] { "TenantId", "Mode", "Created" },
                filter: "[Status] IN (4, 5) AND [ExternalOrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_SaleDocumentId_Mode",
                table: "Invoices",
                columns: new[] { "TenantId", "SaleDocumentId", "Mode" },
                unique: true,
                filter: "[SaleDocumentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_Status",
                table: "Invoices",
                columns: new[] { "TenantId", "Status" },
                filter: "[Status] IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Invoices");

            migrationBuilder.DropColumn(
                name: "CounterEArchivePrefix",
                table: "InvoicingSettings");

            migrationBuilder.RenameColumn(
                name: "OnlineEArchivePrefix",
                table: "InvoicingSettings",
                newName: "EArchivePrefix");

            migrationBuilder.CreateTable(
                name: "OrderInvoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Attempt = table.Column<int>(type: "int", nullable: false),
                    AttemptedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BuyerIsCompany = table.Column<bool>(type: "bit", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    ChannelRecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CheckedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ErrorMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExternalOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    InvoiceNumber = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    LaborSharePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    OrderNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Origin = table.Column<int>(type: "int", nullable: false),
                    PayFlexInstitutionId = table.Column<long>(type: "bigint", nullable: true),
                    ReferenceNumber = table.Column<long>(type: "bigint", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    SpecialBase = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    TrackNumber = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VatAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ViewUrl = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Carrier = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Items = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Seller = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderInvoices", x => x.Id);
                });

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
    }
}
