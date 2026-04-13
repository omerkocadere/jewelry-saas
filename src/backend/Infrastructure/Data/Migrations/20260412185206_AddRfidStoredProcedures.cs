using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRfidStoredProcedures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE OR ALTER PROCEDURE [dbo].[RFID_GetProducts]
                    @TenantId INT = 1,
                    @StoreId  INT = NULL
                AS
                BEGIN
                    SET NOCOUNT ON;

                    SELECT
                        p.Id,
                        p.Code,
                        p.CustomBarcode,
                        c.Name   AS CategoryName,
                        p.MetalType,
                        p.Purity,
                        p.GrossWeight,
                        p.NetWeight,
                        p.State,        -- ProductState enum: Active = 1
                        s.Name   AS StoreName
                    FROM Products p
                    INNER JOIN Categories c ON p.CategoryId = c.Id
                    INNER JOIN Stores    s ON p.StoreId    = s.Id
                                        AND s.IsDeleted    = 0
                    WHERE p.TenantId  = @TenantId
                      AND p.IsDeleted  = 0
                      AND p.State      = 1  -- ProductState.Active
                      AND (@StoreId IS NULL OR p.StoreId = @StoreId)
                    ORDER BY p.Code;
                END
                """
            );

            migrationBuilder.Sql(
                """
                CREATE OR ALTER PROCEDURE [dbo].[RFID_InsInventoryStock]
                    @not      NVARCHAR(2000),
                    @xmlstr   NVARCHAR(MAX)  = NULL,
                    @TenantId INT            = 1,
                    @StoreId  INT            = 1
                AS
                BEGIN
                    SET NOCOUNT ON;
                    SET XACT_ABORT ON;

                    IF @xmlstr IS NULL OR LEN(@xmlstr) = 0
                        RETURN;

                    DECLARE @x XML = @xmlstr;

                    BEGIN TRANSACTION;

                    INSERT INTO InventoryStocks (TenantId, StoreId, Notes, Created)
                    VALUES (@TenantId, @StoreId, @not, SYSDATETIMEOFFSET());

                    DECLARE @id INT = SCOPE_IDENTITY();

                    INSERT INTO InventoryStockDetails (InventoryStockId, ProductId)
                    SELECT DISTINCT @id, T.c.value('.', 'INT')
                    FROM @x.nodes('/MyData/Table/ProductId') AS T(c);

                    COMMIT TRANSACTION;

                    SELECT @id AS InventoryStockId;
                END
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS [dbo].[RFID_GetProducts];");
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS [dbo].[RFID_InsInventoryStock];");
        }
    }
}
