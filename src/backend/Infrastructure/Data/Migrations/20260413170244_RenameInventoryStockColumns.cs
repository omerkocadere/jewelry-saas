using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RenameInventoryStockColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(name: "UnknownCount", table: "InventoryStocks", newName: "SurplusCount");

            migrationBuilder.RenameColumn(
                name: "TotalActiveInStore",
                table: "InventoryStocks",
                newName: "StockAtCount"
            );

            // Update SP to use renamed columns.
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
                    SET StockAtCount = @TotalActive,
                        FoundCount   = @FoundCount,
                        MissingCount = @TotalActive  - @FoundCount,
                        SurplusCount = @ScannedCount - @FoundCount
                    WHERE Id = @id;

                    DROP TABLE #ScannedProducts;

                    COMMIT TRANSACTION;

                    SELECT @id AS InventoryStockId;
                END
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Revert SP to use old column names.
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

            migrationBuilder.RenameColumn(name: "SurplusCount", table: "InventoryStocks", newName: "UnknownCount");

            migrationBuilder.RenameColumn(
                name: "StockAtCount",
                table: "InventoryStocks",
                newName: "TotalActiveInStore"
            );
        }
    }
}
