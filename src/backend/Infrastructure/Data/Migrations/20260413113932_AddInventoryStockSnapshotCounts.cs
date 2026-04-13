using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockSnapshotCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FoundCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MissingCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TotalActiveInStore",
                table: "InventoryStocks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "UnknownCount",
                table: "InventoryStocks",
                type: "int",
                nullable: true);

            // Update SP: adds snapshot INSERT + summary count computation.
            // Also fixes CustomBarcode-based resolution (XML contains CustomBarcode int values, not ProductIds).
            migrationBuilder.Sql(
                """
                CREATE OR ALTER PROCEDURE [dbo].[RFID_InsInventoryStock]
                    @not    NVARCHAR(2000) = '',
                    @xmlstr NVARCHAR(MAX)  = NULL
                AS
                BEGIN
                    SET NOCOUNT ON;
                    SET XACT_ABORT ON;

                    IF @xmlstr IS NULL OR LEN(@xmlstr) = 0
                        RETURN;

                    DECLARE @x        XML = @xmlstr;
                    DECLARE @TenantId INT = 1;
                    DECLARE @StoreId  INT = 1;

                    BEGIN TRANSACTION;

                    INSERT INTO InventoryStocks (TenantId, StoreId, Notes, Created)
                    VALUES (@TenantId, @StoreId, @not, SYSDATETIMEOFFSET());

                    DECLARE @id INT = SCOPE_IDENTITY();

                    SELECT DISTINCT @id AS InventoryStockId, p.Id AS ProductId
                    INTO #ScannedProducts
                    FROM @x.nodes('/MyData/Table/ProductId') AS T(c)
                    INNER JOIN Products p ON p.CustomBarcode = T.c.value('.', 'NVARCHAR(100)');

                    INSERT INTO InventoryStockDetails (InventoryStockId, ProductId)
                    SELECT InventoryStockId, ProductId FROM #ScannedProducts;

                    INSERT INTO InventoryStockProductSnapshots
                        (InventoryStockId, ProductId, Code, CustomBarcode, ShortCode, CategoryName, MetalType, Purity, GrossWeight, NetWeight)
                    SELECT @id, p.Id, p.Code, p.CustomBarcode, p.ShortCode, c.Name, p.MetalType, p.Purity, p.GrossWeight, p.NetWeight
                    FROM Products p
                    INNER JOIN Categories c ON c.Id = p.CategoryId
                    WHERE p.TenantId  = @TenantId
                      AND p.StoreId   = @StoreId
                      AND p.IsDeleted = 0
                      AND p.State     = 1;

                    DECLARE @TotalActive  INT;
                    DECLARE @FoundCount   INT;
                    DECLARE @ScannedCount INT;

                    SELECT @TotalActive  = COUNT(*) FROM InventoryStockProductSnapshots WHERE InventoryStockId = @id;
                    SELECT @ScannedCount = COUNT(*) FROM InventoryStockDetails           WHERE InventoryStockId = @id;

                    SELECT @FoundCount = COUNT(*)
                    FROM InventoryStockDetails d
                    WHERE d.InventoryStockId = @id
                      AND EXISTS (SELECT 1 FROM InventoryStockProductSnapshots s
                                  WHERE s.InventoryStockId = @id AND s.ProductId = d.ProductId);

                    UPDATE InventoryStocks
                    SET TotalActiveInStore = @TotalActive,
                        FoundCount         = @FoundCount,
                        MissingCount       = @TotalActive  - @FoundCount,
                        UnknownCount       = @ScannedCount - @FoundCount
                    WHERE Id = @id;

                    DROP TABLE #ScannedProducts;

                    COMMIT TRANSACTION;

                    SELECT @id AS InventoryStockId;
                END
                """
            );

            migrationBuilder.CreateTable(
                name: "InventoryStockProductSnapshots",
                columns: table => new
                {
                    InventoryStockId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    CustomBarcode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ShortCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CategoryName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    MetalType = table.Column<int>(type: "int", nullable: false),
                    Purity = table.Column<int>(type: "int", nullable: false),
                    GrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: true),
                    NetWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryStockProductSnapshots", x => new { x.InventoryStockId, x.ProductId });
                    table.ForeignKey(
                        name: "FK_InventoryStockProductSnapshots_InventoryStocks_InventoryStockId",
                        column: x => x.InventoryStockId,
                        principalTable: "InventoryStocks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revert SP to version without snapshot logic (table is dropped below).
            migrationBuilder.Sql(
                """
                CREATE OR ALTER PROCEDURE [dbo].[RFID_InsInventoryStock]
                    @not    NVARCHAR(2000) = '',
                    @xmlstr NVARCHAR(MAX)  = NULL
                AS
                BEGIN
                    SET NOCOUNT ON;
                    SET XACT_ABORT ON;

                    IF @xmlstr IS NULL OR LEN(@xmlstr) = 0
                        RETURN;

                    DECLARE @x        XML = @xmlstr;
                    DECLARE @TenantId INT = 1;
                    DECLARE @StoreId  INT = 1;

                    BEGIN TRANSACTION;

                    INSERT INTO InventoryStocks (TenantId, StoreId, Notes, Created)
                    VALUES (@TenantId, @StoreId, @not, SYSDATETIMEOFFSET());

                    DECLARE @id INT = SCOPE_IDENTITY();

                    SELECT DISTINCT @id AS InventoryStockId, p.Id AS ProductId
                    INTO #ScannedProducts
                    FROM @x.nodes('/MyData/Table/ProductId') AS T(c)
                    INNER JOIN Products p ON p.CustomBarcode = T.c.value('.', 'NVARCHAR(100)');

                    INSERT INTO InventoryStockDetails (InventoryStockId, ProductId)
                    SELECT InventoryStockId, ProductId FROM #ScannedProducts;

                    DROP TABLE #ScannedProducts;

                    COMMIT TRANSACTION;

                    SELECT @id AS InventoryStockId;
                END
                """
            );

            migrationBuilder.DropTable(
                name: "InventoryStockProductSnapshots");

            migrationBuilder.DropColumn(
                name: "FoundCount",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "MissingCount",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "TotalActiveInStore",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "UnknownCount",
                table: "InventoryStocks");
        }
    }
}
