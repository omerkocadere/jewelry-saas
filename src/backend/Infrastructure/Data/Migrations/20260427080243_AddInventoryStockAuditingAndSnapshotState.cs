using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockAuditingAndSnapshotState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_InventoryStockDetails_InventoryStocks_InventoryStockId' AND parent_object_id = OBJECT_ID('InventoryStockDetails'))
                    ALTER TABLE [InventoryStockDetails] DROP CONSTRAINT [FK_InventoryStockDetails_InventoryStocks_InventoryStockId];
                """
            );

            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId' AND parent_object_id = OBJECT_ID('InventoryStockProductSnapshots'))
                    ALTER TABLE [InventoryStockProductSnapshots] DROP CONSTRAINT [FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId];
                """
            );

            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ProductImages_Products_ProductId' AND parent_object_id = OBJECT_ID('ProductImages'))
                    ALTER TABLE [ProductImages] DROP CONSTRAINT [FK_ProductImages_Products_ProductId];
                """
            );

            migrationBuilder.Sql(
                """
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SubscriptionPeriods_Subscriptions_SubscriptionId' AND parent_object_id = OBJECT_ID('SubscriptionPeriods'))
                    ALTER TABLE [SubscriptionPeriods] DROP CONSTRAINT [FK_SubscriptionPeriods_Subscriptions_SubscriptionId];
                """
            );

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('InventoryStocks') AND name = 'CreatedBy')
                    ALTER TABLE [InventoryStocks] ADD [CreatedBy] int NULL;
                """
            );

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('InventoryStocks') AND name = 'LastModified')
                    ALTER TABLE [InventoryStocks] ADD [LastModified] datetimeoffset NULL;
                """
            );

            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('InventoryStocks') AND name = 'LastModifiedBy')
                    ALTER TABLE [InventoryStocks] ADD [LastModifiedBy] int NULL;
                """
            );

            // ProductState.Active — existing snapshots were of active products
            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('InventoryStockProductSnapshots') AND name = 'State')
                    ALTER TABLE [InventoryStockProductSnapshots] ADD [State] int NOT NULL DEFAULT 1;
                """
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockDetails_InventoryStocks_InventoryStockId",
                table: "InventoryStockDetails",
                column: "InventoryStockId",
                principalTable: "InventoryStocks",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId",
                table: "InventoryStockProductSnapshots",
                column: "InventoryStockId",
                principalTable: "InventoryStocks",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_ProductImages_Products_ProductId",
                table: "ProductImages",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id"
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionPeriods_Subscriptions_SubscriptionId",
                table: "SubscriptionPeriods",
                column: "SubscriptionId",
                principalTable: "Subscriptions",
                principalColumn: "Id"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockDetails_InventoryStocks_InventoryStockId",
                table: "InventoryStockDetails"
            );

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId",
                table: "InventoryStockProductSnapshots"
            );

            migrationBuilder.DropForeignKey(name: "FK_ProductImages_Products_ProductId", table: "ProductImages");

            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionPeriods_Subscriptions_SubscriptionId",
                table: "SubscriptionPeriods"
            );

            migrationBuilder.DropColumn(name: "CreatedBy", table: "InventoryStocks");

            migrationBuilder.DropColumn(name: "LastModified", table: "InventoryStocks");

            migrationBuilder.DropColumn(name: "LastModifiedBy", table: "InventoryStocks");

            migrationBuilder.DropColumn(name: "State", table: "InventoryStockProductSnapshots");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockDetails_InventoryStocks_InventoryStockId",
                table: "InventoryStockDetails",
                column: "InventoryStockId",
                principalTable: "InventoryStocks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId",
                table: "InventoryStockProductSnapshots",
                column: "InventoryStockId",
                principalTable: "InventoryStocks",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_ProductImages_Products_ProductId",
                table: "ProductImages",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionPeriods_Subscriptions_SubscriptionId",
                table: "SubscriptionPeriods",
                column: "SubscriptionId",
                principalTable: "Subscriptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade
            );
        }
    }
}
