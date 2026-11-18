using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The cancel reasons and the payment notes become rows of their own, and an order holds them by id: a rename follows
    /// the orders, a retired entry stays on them. Nothing is dropped before it is carried over — the lists as the settings
    /// row held them, the words the orders held that the list no longer has (retired), and each order's own.
    /// </summary>
    public partial class OrderChoiceTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TrackedOrders_CancelReason",
                table: "TrackedOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderTrackingSettings_CancelReasons",
                table: "OrderTrackingSettings");

            migrationBuilder.CreateTable(
                name: "OrderCancelReasons",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderCancelReasons", x => x.Id);
                    table.UniqueConstraint("AK_OrderCancelReasons_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "OrderPaymentNotes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderPaymentNotes", x => x.Id);
                    table.UniqueConstraint("AK_OrderPaymentNotes_TenantId_Id", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderCancelReasons_TenantId_Name",
                table: "OrderCancelReasons",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderPaymentNotes_TenantId_Name",
                table: "OrderPaymentNotes",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.AddColumn<int>(
                name: "CancelReasonId",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CancelSystemReason",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentNoteId",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            // ── carry the words over ──────────────────────────────────────────────────────────────────────────────
            // 1. Each tenant's lists as the settings row held them, in use. GROUP BY folds the names the database's
            //    case-insensitive collation holds to one, as the unique index will.
            migrationBuilder.Sql(@"
INSERT INTO [OrderCancelReasons] ([Created], [TenantId], [Name], [IsActive])
SELECT SYSDATETIMEOFFSET(), x.[TenantId], x.[Name], 1
FROM (
    SELECT s.[TenantId], CAST(j.[value] AS nvarchar(200)) AS [Name]
    FROM [OrderTrackingSettings] s
    CROSS APPLY OPENJSON(s.[CancelReasonChoices]) j
    WHERE LTRIM(RTRIM(j.[value])) <> N''
) x
GROUP BY x.[TenantId], x.[Name];

INSERT INTO [OrderPaymentNotes] ([Created], [TenantId], [Name], [IsActive])
SELECT SYSDATETIMEOFFSET(), x.[TenantId], x.[Name], 1
FROM (
    SELECT s.[TenantId], CAST(j.[value] AS nvarchar(200)) AS [Name]
    FROM [OrderTrackingSettings] s
    CROSS APPLY OPENJSON(s.[PaymentNoteChoices]) j
    WHERE LTRIM(RTRIM(j.[value])) <> N''
) x
GROUP BY x.[TenantId], x.[Name];");

            // 2. The words orders hold that the list no longer has — retired, so the order still reads them and the
            //    filters still find it. A value longer than an entry is cut to fit: an old order's free-text note.
            migrationBuilder.Sql(@"
INSERT INTO [OrderCancelReasons] ([Created], [TenantId], [Name], [IsActive])
SELECT SYSDATETIMEOFFSET(), x.[TenantId], x.[Name], 0
FROM (
    SELECT o.[TenantId], LEFT(o.[CancelReason], 200) AS [Name]
    FROM [TrackedOrders] o
    WHERE o.[CancelReason] IS NOT NULL
      AND o.[CancelReason] NOT IN (N'ikas''ta iptal edildi', N'Neden kaydedilmemiş')
    GROUP BY o.[TenantId], LEFT(o.[CancelReason], 200)
) x
WHERE NOT EXISTS (
    SELECT 1 FROM [OrderCancelReasons] r WHERE r.[TenantId] = x.[TenantId] AND r.[Name] = x.[Name]
);

INSERT INTO [OrderPaymentNotes] ([Created], [TenantId], [Name], [IsActive])
SELECT SYSDATETIMEOFFSET(), x.[TenantId], x.[Name], 0
FROM (
    SELECT o.[TenantId], LEFT(o.[PaymentNote], 200) AS [Name]
    FROM [TrackedOrders] o
    WHERE o.[PaymentNote] IS NOT NULL AND LTRIM(RTRIM(o.[PaymentNote])) <> N''
    GROUP BY o.[TenantId], LEFT(o.[PaymentNote], 200)
) x
WHERE NOT EXISTS (
    SELECT 1 FROM [OrderPaymentNotes] n WHERE n.[TenantId] = x.[TenantId] AND n.[Name] = x.[Name]
);");

            // 3. Each order's own: the system's two reasons are a column of their own, the rest are entries by id.
            migrationBuilder.Sql(@"
UPDATE [TrackedOrders] SET [CancelSystemReason] = 1 WHERE [CancelReason] = N'ikas''ta iptal edildi';
UPDATE [TrackedOrders] SET [CancelSystemReason] = 2 WHERE [CancelReason] = N'Neden kaydedilmemiş';

UPDATE o SET o.[CancelReasonId] = r.[Id]
FROM [TrackedOrders] o
JOIN [OrderCancelReasons] r ON r.[TenantId] = o.[TenantId] AND r.[Name] = LEFT(o.[CancelReason], 200)
WHERE o.[CancelReason] IS NOT NULL
  AND o.[CancelReason] NOT IN (N'ikas''ta iptal edildi', N'Neden kaydedilmemiş');

UPDATE o SET o.[PaymentNoteId] = n.[Id]
FROM [TrackedOrders] o
JOIN [OrderPaymentNotes] n ON n.[TenantId] = o.[TenantId] AND n.[Name] = LEFT(o.[PaymentNote], 200)
WHERE o.[PaymentNote] IS NOT NULL AND LTRIM(RTRIM(o.[PaymentNote])) <> N'';");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "PaymentNote",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CancelReasonChoices",
                table: "OrderTrackingSettings");

            migrationBuilder.DropColumn(
                name: "PaymentNoteChoices",
                table: "OrderTrackingSettings");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_CancelReasonId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CancelReasonId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_PaymentNoteId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "PaymentNoteId" });

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_OrderCancelReasons_TenantId_CancelReasonId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CancelReasonId" },
                principalTable: "OrderCancelReasons",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_OrderPaymentNotes_TenantId_PaymentNoteId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "PaymentNoteId" },
                principalTable: "OrderPaymentNotes",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // Last, over the carried rows: a cancelled order that lost its reason in the move fails the migration here
            // instead of reading blank afterwards.
            migrationBuilder.AddCheckConstraint(
                name: "CK_TrackedOrders_CancelReason",
                table: "TrackedOrders",
                sql: "([Status] = 4 AND (([CancelReasonId] IS NOT NULL AND [CancelSystemReason] IS NULL) OR ([CancelReasonId] IS NULL AND [CancelSystemReason] IS NOT NULL))) OR ([Status] <> 4 AND [CancelReasonId] IS NULL AND [CancelSystemReason] IS NULL AND [CancelNote] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TrackedOrders_CancelReason",
                table: "TrackedOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_OrderCancelReasons_TenantId_CancelReasonId",
                table: "TrackedOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_OrderPaymentNotes_TenantId_PaymentNoteId",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_CancelReasonId",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_PaymentNoteId",
                table: "TrackedOrders");

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "TrackedOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentNote",
                table: "TrackedOrders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReasonChoices",
                table: "OrderTrackingSettings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[\"Müşteri vazgeçti\",\"Ödeme gelmedi\",\"Stokta yok\",\"Mükerrer sipariş\"]'");

            migrationBuilder.AddColumn<string>(
                name: "PaymentNoteChoices",
                table: "OrderTrackingSettings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[]'");

            // The words go back where they came from: each order's own, and each tenant's lists as the entries in use.
            migrationBuilder.Sql(@"
UPDATE [TrackedOrders] SET [CancelReason] = N'ikas''ta iptal edildi' WHERE [CancelSystemReason] = 1;
UPDATE [TrackedOrders] SET [CancelReason] = N'Neden kaydedilmemiş' WHERE [CancelSystemReason] = 2;
UPDATE o SET o.[CancelReason] = r.[Name]
FROM [TrackedOrders] o JOIN [OrderCancelReasons] r ON r.[TenantId] = o.[TenantId] AND r.[Id] = o.[CancelReasonId];
UPDATE o SET o.[PaymentNote] = n.[Name]
FROM [TrackedOrders] o JOIN [OrderPaymentNotes] n ON n.[TenantId] = o.[TenantId] AND n.[Id] = o.[PaymentNoteId];

UPDATE s SET s.[CancelReasonChoices] = x.[Json]
FROM [OrderTrackingSettings] s
JOIN (
    SELECT [TenantId], N'[' + STRING_AGG(N'""' + STRING_ESCAPE([Name], 'json') + N'""', N',') + N']' AS [Json]
    FROM [OrderCancelReasons] WHERE [IsActive] = 1 GROUP BY [TenantId]
) x ON x.[TenantId] = s.[TenantId];
UPDATE s SET s.[PaymentNoteChoices] = x.[Json]
FROM [OrderTrackingSettings] s
JOIN (
    SELECT [TenantId], N'[' + STRING_AGG(N'""' + STRING_ESCAPE([Name], 'json') + N'""', N',') + N']' AS [Json]
    FROM [OrderPaymentNotes] WHERE [IsActive] = 1 GROUP BY [TenantId]
) x ON x.[TenantId] = s.[TenantId];");

            migrationBuilder.DropColumn(
                name: "CancelReasonId",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CancelSystemReason",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "PaymentNoteId",
                table: "TrackedOrders");

            migrationBuilder.DropTable(
                name: "OrderCancelReasons");

            migrationBuilder.DropTable(
                name: "OrderPaymentNotes");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TrackedOrders_CancelReason",
                table: "TrackedOrders",
                sql: "([Status] = 4 AND [CancelReason] IS NOT NULL AND [CancelReason] <> N'') OR ([Status] <> 4 AND [CancelReason] IS NULL AND [CancelNote] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderTrackingSettings_CancelReasons",
                table: "OrderTrackingSettings",
                sql: "[CancelReasonChoices] <> N'[]'");
        }
    }
}
