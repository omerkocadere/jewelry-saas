using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>
/// Hedef veritabanindaki (prod) tenant 1 durumunu okur. Yalnizca SELECT.
/// Diger tenantlarin verisine tek bir sorgu bile gitmez; tek istisna, commit oncesi
/// "digerlerinin urun sayisi degismedi" kontrolu icin okunan toplam sayidir.
/// </summary>
internal sealed class TargetReader(string connectionString, int tenantId)
{
    public async Task<TargetState> ReadAsync()
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        var tenantName = await ReadTenantNameAsync(connection);
        var stores = await ReadStoresAsync(connection);
        var users = await ReadUsersAsync(connection);
        var (categories, sequences, counters) = await ReadCategoriesAndSequencesAsync(connection);

        var productCount = await connection.ScalarIntAsync($"SELECT COUNT(*) FROM Products WHERE TenantId = {tenantId}");
        var otherTenantCount = await connection.ScalarIntAsync(
            $"SELECT COUNT(*) FROM Products WHERE TenantId <> {tenantId}"
        );

        return new TargetState
        {
            TenantName = tenantName,
            Stores = stores,
            Users = users,
            CategoriesById = categories,
            CodeSequenceByCategory = sequences,
            ExistingCountersByCategory = counters,
            ProductCount = productCount,
            OtherTenantProductCount = otherTenantCount,
        };
    }

    private async Task<string> ReadTenantNameAsync(SqlConnection connection)
    {
        await using var command = new SqlCommand("SELECT Name FROM Tenants WHERE Id = @tenantId", connection);
        command.Parameters.AddWithValue("@tenantId", tenantId);

        return await command.ExecuteScalarAsync() as string
            ?? throw new InvalidOperationException($"DURDURULDU: hedef tenant {tenantId} bulunamadi.");
    }

    private async Task<IReadOnlyList<StoreRow>> ReadStoresAsync(SqlConnection connection)
    {
        await using var command = new SqlCommand(
            "SELECT Id, Name, Description FROM Stores WHERE TenantId = @tenantId AND IsDeleted = 0 ORDER BY Id",
            connection
        );
        command.Parameters.AddWithValue("@tenantId", tenantId);

        var rows = new List<StoreRow>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add(new StoreRow(reader.Get<int>("Id"), reader.Get<string>("Name"), reader.GetNullableString("Description")));

        return rows;
    }

    private async Task<IReadOnlyList<UserRow>> ReadUsersAsync(SqlConnection connection)
    {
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

    /// <summary>
    /// Kategoriler ve her kategori icin bir sonraki urun kodunun baslayacagi sira.
    /// <para>
    /// Sira, ProductCodeCounters'daki degerin degil, onunla mevcut kodlardan okunan en buyuk
    /// sira numarasinin buyugu. Ikisi ayrisabiliyor: tenant 1'de kategori 1 sayaci 3'te
    /// ama ayni kategoride ALY-00001..8 kodlu, baska bir kategori kodundan devralinmis
    /// sekiz urun daha var. Yalnizca sayaca guvenmek UNIQUE(TenantId, Code)'u kirardi.
    /// </para>
    /// </summary>
    private async Task<(
        IReadOnlyDictionary<int, CategoryRow> Categories,
        IReadOnlyDictionary<int, int> Sequences,
        IReadOnlyDictionary<int, int> Counters
    )> ReadCategoriesAndSequencesAsync(SqlConnection connection)
    {
        const string sql = """
            SELECT  c.Id                                AS CategoryId,
                    c.Code                              AS CategoryCode,
                    c.Name                              AS CategoryName,
                    ISNULL(cc.LastSequence, 0)          AS CounterSequence,
                    cc.LastSequence                     AS RawCounter,
                    ISNULL(MAX(TRY_CONVERT(int, REPLACE(SUBSTRING(p.Code, LEN(c.Code) + 1, 20), '-', ''))), 0)
                                                        AS MaxCodeSequence
            FROM        Categories c
            LEFT JOIN   ProductCodeCounters cc ON cc.TenantId = @tenantId AND cc.CategoryId = c.Id
            LEFT JOIN   Products p             ON p.TenantId  = @tenantId AND p.Code LIKE c.Code + '%'
            GROUP BY    c.Id, c.Code, c.Name, cc.LastSequence
            ORDER BY    c.Id
            """;

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@tenantId", tenantId);

        var categories = new Dictionary<int, CategoryRow>();
        var sequences = new Dictionary<int, int>();
        var counters = new Dictionary<int, int>();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var id = reader.Get<int>("CategoryId");
            categories[id] = new CategoryRow(id, reader.Get<string>("CategoryCode"), reader.Get<string>("CategoryName"));
            sequences[id] = Math.Max(reader.Get<int>("CounterSequence"), reader.Get<int>("MaxCodeSequence"));

            if (reader.GetNullable<int>("RawCounter") is { } raw)
                counters[id] = raw;
        }

        return (categories, sequences, counters);
    }
}
