using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrderProductKinds",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderProductKinds", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "OrderTrackingSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ImportFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MerchantId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    OrdersCheckedUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CatalogSyncedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderTrackingSettings", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "ProductionStages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsReadyToShip = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionStages", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "TrackedOrderCounters",
                columns: table => new
                {
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackedOrderCounters", x => x.TenantId);
                }
            );

            migrationBuilder.CreateTable(
                name: "TrackedOrders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ExternalOrderId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ExternalOrderNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    OrderedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CustomerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    City = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    District = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    AddressLine = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CustomerOrderCount = table.Column<int>(type: "int", nullable: false),
                    PaymentMethod = table.Column<int>(type: "int", nullable: true),
                    PaymentNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ShippingFee = table.Column<decimal>(
                        type: "decimal(18,2)",
                        precision: 18,
                        scale: 2,
                        nullable: false
                    ),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    GiftNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CustomerNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SpecialShipDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsUrgent = table.Column<bool>(type: "bit", nullable: false),
                    Carrier = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TrackingNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TrackingLink = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ShippedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeliveredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SearchKey = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackedOrders", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "VariantFieldMappings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    VariantTypeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Field = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VariantFieldMappings", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "OrderCatalogProducts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ExternalProductId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ImageId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    PersonalizationPrompt = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    KindId = table.Column<int>(type: "int", nullable: true),
                    Fulfilment = table.Column<int>(type: "int", nullable: true),
                    Aliases = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SearchKey = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    Variants = table.Column<string>(type: "nvarchar(max)", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderCatalogProducts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderCatalogProducts_OrderProductKinds_KindId",
                        column: x => x.KindId,
                        principalTable: "OrderProductKinds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "OrderProductGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    KindId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderProductGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderProductGroups_OrderProductKinds_KindId",
                        column: x => x.KindId,
                        principalTable: "OrderProductKinds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "TrackedOrderCalls",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TrackedOrderId = table.Column<int>(type: "int", nullable: false),
                    CalledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CallBackOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackedOrderCalls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackedOrderCalls_TrackedOrders_TrackedOrderId",
                        column: x => x.TrackedOrderId,
                        principalTable: "TrackedOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "TrackedOrderEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TrackedOrderId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Detail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackedOrderEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackedOrderEvents_TrackedOrders_TrackedOrderId",
                        column: x => x.TrackedOrderId,
                        principalTable: "TrackedOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "TrackedOrderLines",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                    TrackedOrderId = table.Column<int>(type: "int", nullable: false),
                    CatalogProductId = table.Column<int>(type: "int", nullable: true),
                    ExternalProductId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ExternalLineId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ProductName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ImageId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Personalization = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Figure = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ChainType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Size = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Plating = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    StoneStyle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DesignTemplate = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    FontByImage = table.Column<bool>(type: "bit", nullable: false),
                    ProductionStageId = table.Column<int>(type: "int", nullable: true),
                    ExtraOptions = table.Column<string>(type: "nvarchar(max)", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackedOrderLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackedOrderLines_OrderCatalogProducts_CatalogProductId",
                        column: x => x.CatalogProductId,
                        principalTable: "OrderCatalogProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_TrackedOrderLines_ProductionStages_ProductionStageId",
                        column: x => x.ProductionStageId,
                        principalTable: "ProductionStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_TrackedOrderLines_TrackedOrders_TrackedOrderId",
                        column: x => x.TrackedOrderId,
                        principalTable: "TrackedOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "OrderCatalogProductGroups",
                columns: table => new
                {
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    GroupId = table.Column<int>(type: "int", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderCatalogProductGroups", x => new { x.ProductId, x.GroupId });
                    table.ForeignKey(
                        name: "FK_OrderCatalogProductGroups_OrderCatalogProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "OrderCatalogProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_OrderCatalogProductGroups_OrderProductGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "OrderProductGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProductGroups_GroupId",
                table: "OrderCatalogProductGroups",
                column: "GroupId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProducts_KindId",
                table: "OrderCatalogProducts",
                column: "KindId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderCatalogProducts_TenantId_ExternalProductId",
                table: "OrderCatalogProducts",
                columns: new[] { "TenantId", "ExternalProductId" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderProductGroups_KindId",
                table: "OrderProductGroups",
                column: "KindId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderProductGroups_TenantId_KindId_Name",
                table: "OrderProductGroups",
                columns: new[] { "TenantId", "KindId", "Name" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderProductKinds_TenantId_Name",
                table: "OrderProductKinds",
                columns: new[] { "TenantId", "Name" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderTrackingSettings_TenantId",
                table: "OrderTrackingSettings",
                column: "TenantId",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_ProductionStages_TenantId_Name",
                table: "ProductionStages",
                columns: new[] { "TenantId", "Name" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderCalls_TrackedOrderId",
                table: "TrackedOrderCalls",
                column: "TrackedOrderId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderEvents_TrackedOrderId",
                table: "TrackedOrderEvents",
                column: "TrackedOrderId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_CatalogProductId",
                table: "TrackedOrderLines",
                column: "CatalogProductId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_ProductionStageId",
                table: "TrackedOrderLines",
                column: "ProductionStageId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TrackedOrderId",
                table: "TrackedOrderLines",
                column: "TrackedOrderId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_ExternalOrderId",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "ExternalOrderId" },
                unique: true,
                filter: "[ExternalOrderId] IS NOT NULL"
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_Number",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "Number" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_Status_OrderedAt",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "Status", "OrderedAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_VariantFieldMappings_TenantId_VariantTypeName",
                table: "VariantFieldMappings",
                columns: new[] { "TenantId", "VariantTypeName" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "OrderCatalogProductGroups");

            migrationBuilder.DropTable(name: "OrderTrackingSettings");

            migrationBuilder.DropTable(name: "TrackedOrderCalls");

            migrationBuilder.DropTable(name: "TrackedOrderCounters");

            migrationBuilder.DropTable(name: "TrackedOrderEvents");

            migrationBuilder.DropTable(name: "TrackedOrderLines");

            migrationBuilder.DropTable(name: "VariantFieldMappings");

            migrationBuilder.DropTable(name: "OrderProductGroups");

            migrationBuilder.DropTable(name: "OrderCatalogProducts");

            migrationBuilder.DropTable(name: "ProductionStages");

            migrationBuilder.DropTable(name: "TrackedOrders");

            migrationBuilder.DropTable(name: "OrderProductKinds");
        }
    }
}
