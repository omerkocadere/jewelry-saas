using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>
/// Kaynak veritabanini (KuyumSmartTest) yalnizca OKUR. Bu sinifta tek bir yazma ifadesi yoktur.
/// </summary>
internal sealed class SourceReader(string connectionString, int tenantId)
{
    private const string ProductColumns = """
        Id, Code, PricingMode, MetalType, Purity, GrossWeight, NetWeight, Workmanship,
        FixedCost, FixedCostCurrency, ProfitMargin, State, TrashedAt, IsPublic, ShortCode,
        CustomBarcode, Description, TenantId, StoreId, CategoryId, Created, CreatedBy,
        LastModified, LastModifiedBy, IsDeleted, DeletedAt, DeletedBy, SoldAt,
        SoldByUserFullName, SoldByUserId, SoldCurrencyCode, SoldPrice, ProductName, MeasurementValue,
        SoldFineValue
        """;

    public async Task<IReadOnlyList<ProductRow>> ReadProductsAsync()
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        // Kaynak Id sirasi korunuyor: hedefte de ayni goreli sirada Id alsinlar.
        await using var command = new SqlCommand(
            $"SELECT {ProductColumns} FROM Products WHERE TenantId = @tenantId ORDER BY Id",
            connection
        );
        command.Parameters.AddWithValue("@tenantId", tenantId);

        var rows = new List<ProductRow>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(
                new ProductRow
                {
                    Id = reader.Get<int>("Id"),
                    Code = reader.Get<string>("Code"),
                    PricingMode = reader.Get<int>("PricingMode"),
                    MetalType = reader.GetNullable<int>("MetalType"),
                    Purity = reader.GetNullable<int>("Purity"),
                    GrossWeight = reader.GetNullable<decimal>("GrossWeight"),
                    NetWeight = reader.GetNullable<decimal>("NetWeight"),
                    Workmanship = reader.GetNullable<decimal>("Workmanship"),
                    FixedCost = reader.GetNullable<decimal>("FixedCost"),
                    FixedCostCurrency = reader.GetNullable<int>("FixedCostCurrency"),
                    ProfitMargin = reader.Get<decimal>("ProfitMargin"),
                    State = reader.Get<int>("State"),
                    TrashedAt = reader.GetNullable<DateTimeOffset>("TrashedAt"),
                    IsPublic = reader.Get<bool>("IsPublic"),
                    ShortCode = reader.GetNullableString("ShortCode"),
                    CustomBarcode = reader.GetNullableString("CustomBarcode"),
                    Description = reader.GetNullableString("Description"),
                    TenantId = reader.Get<int>("TenantId"),
                    StoreId = reader.Get<int>("StoreId"),
                    CategoryId = reader.Get<int>("CategoryId"),
                    Created = reader.Get<DateTimeOffset>("Created"),
                    CreatedBy = reader.GetNullable<int>("CreatedBy"),
                    LastModified = reader.GetNullable<DateTimeOffset>("LastModified"),
                    LastModifiedBy = reader.GetNullable<int>("LastModifiedBy"),
                    IsDeleted = reader.Get<bool>("IsDeleted"),
                    DeletedAt = reader.GetNullable<DateTimeOffset>("DeletedAt"),
                    DeletedBy = reader.GetNullable<int>("DeletedBy"),
                    SoldAt = reader.GetNullable<DateTimeOffset>("SoldAt"),
                    SoldByUserFullName = reader.GetNullableString("SoldByUserFullName"),
                    SoldByUserId = reader.GetNullable<int>("SoldByUserId"),
                    SoldCurrencyCode = reader.GetNullable<int>("SoldCurrencyCode"),
                    SoldPrice = reader.GetNullable<decimal>("SoldPrice"),
                    ProductName = reader.GetNullableString("ProductName"),
                    MeasurementValue = reader.GetNullable<decimal>("MeasurementValue"),
                    SoldFineValue = reader.GetNullable<decimal>("SoldFineValue"),
                }
            );
        }

        return rows;
    }

    public async Task<IReadOnlyList<StoreRow>> ReadStoresAsync()
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "SELECT Id, Name, Description FROM Stores WHERE TenantId = @tenantId ORDER BY Id",
            connection
        );
        command.Parameters.AddWithValue("@tenantId", tenantId);

        var rows = new List<StoreRow>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new StoreRow(reader.Get<int>("Id"), reader.Get<string>("Name"), reader.GetNullableString("Description")));

        return rows;
    }

    public async Task<IReadOnlyList<UserRow>> ReadUsersAsync()
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(
            "SELECT Id, FirstName, LastName FROM AspNetUsers WHERE TenantId = @tenantId ORDER BY Id",
            connection
        );
        command.Parameters.AddWithValue("@tenantId", tenantId);

        var rows = new List<UserRow>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new UserRow(reader.Get<int>("Id"), reader.Get<string>("FirstName"), reader.Get<string>("LastName")));

        return rows;
    }
}
