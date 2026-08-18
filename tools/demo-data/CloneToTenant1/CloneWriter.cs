using System.Data;
using Microsoft.Data.SqlClient;

namespace KuyumSmart.Tools.CloneToTenant1;

internal sealed record WriteResult(CloneState State, TransformResult Transform);

/// <summary>
/// Hedef veritabanina (prod) yazan tek sinif. Butun yazma isi tek transaction icinde;
/// sondaki degismezlerden biri bile tutmazsa hicbir degisiklik kalmaz.
/// </summary>
internal sealed class CloneWriter(string connectionString, int tenantId)
{
    /// <summary>
    /// Id araligini onceden ayirir: IDENTITY tohumunu <paramref name="count"/> kadar ileri
    /// atar ve serbest kalan araligi dondurur.
    /// <para>
    /// Neden onceden: ShortCode, (TenantId, ProductId) ciftini kodluyor — Id'yi yazmadan once
    /// bilmek zorundayiz. Prod canli oldugu icin araligi rezerve etmeden yazmak, es zamanli bir
    /// urun eklemesiyle ayni Id'ye oynamak demek.
    /// </para>
    /// <para>
    /// DBCC CHECKIDENT transaction'a dahil degildir: transaction geri alinirsa tohum ileride
    /// kalir ve Id'lerde bir bosluk olusur. Zararsiz.
    /// </para>
    /// </summary>
    public async Task<int> ReserveIdRangeAsync(int count)
    {
        const string sql = """
            DECLARE @old bigint = IDENT_CURRENT('Products');
            DECLARE @new bigint = @old + @count;
            DECLARE @reseed nvarchar(300) =
                N'DBCC CHECKIDENT (''Products'', RESEED, ' + CAST(@new AS nvarchar(20)) + N')';
            EXEC sp_executesql @reseed;
            SELECT CAST(@old AS int);
            """;

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@count", count);

        var lastUsedId = Convert.ToInt32(await command.ExecuteScalarAsync());
        return lastUsedId + 1;
    }

    /// <summary>
    /// --dry-run icin, tohumu ILERLETMEDEN bir sonraki Id'yi okur. Onizlemede basilan Id ve
    /// ShortCode degerleri bu yuzden yalnizca gostergedir; --commit kendi araligini ayirir.
    /// </summary>
    public async Task<int> PeekNextIdAsync()
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        return await connection.ScalarIntAsync("SELECT CAST(IDENT_CURRENT('Products') AS int)") + 1;
    }

    /// <summary>
    /// Magazalari acar, satirlari donusturur, yazar ve dogrular — hepsi tek transaction icinde.
    /// <para>
    /// Donusturme transaction'in ICINDE, cunku acilan magazanin Id'si ancak INSERT'ten sonra
    /// belli oluyor ve satirlar o Id'yi tasimak zorunda. Once yazip sonra StoreId'yi duzeltmek,
    /// gecici de olsa baska bir tenant'in magazasina referans veren satirlar birakirdi.
    /// </para>
    /// </summary>
    public async Task<WriteResult> WriteAsync(
        ClonePlan plan,
        CloneMapper mapper,
        TargetState before,
        IReadOnlyDictionary<int, UserRow> userMap,
        int firstProductId
    )
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        try
        {
            var (storeMap, createdStoreId) = await CreateMissingStoresAsync(connection, transaction, plan);

            var transform = mapper.Transform(
                plan.SourceProducts,
                storeMap,
                userMap,
                before.CategoriesById,
                before.CodeSequenceByCategory,
                firstProductId
            );

            var rows = transform.Rows;
            var firstId = rows[0].Id;
            var lastId = rows[^1].Id;

            await BulkInsertProductsAsync(connection, transaction, rows);
            await UpsertCountersAsync(connection, transaction, transform.NewCounters);
            await VerifyInvariantsAsync(connection, transaction, before, firstId, lastId, rows.Count);

            await transaction.CommitAsync();

            var state = new CloneState
            {
                CompletedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                TenantId = tenantId,
                FirstProductId = firstId,
                LastProductId = lastId,
                ProductCount = rows.Count,
                CreatedStoreId = createdStoreId,
                PreviousCountersByCategory = new Dictionary<int, int>(before.ExistingCountersByCategory),
            };

            return new WriteResult(state, transform);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    /// <summary>Eksik magazalari acar ve kaynak magaza Id'sinden hedef magaza Id'sine tam eslemeyi dondurur.</summary>
    private async Task<(Dictionary<int, int> StoreMap, int? CreatedStoreId)> CreateMissingStoresAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        ClonePlan plan
    )
    {
        var storeMap = new Dictionary<int, int>();
        int? createdStoreId = null;

        foreach (var assignment in plan.StoreAssignments)
        {
            if (assignment.TargetStoreId is { } existing)
            {
                storeMap[assignment.Source.Id] = existing;
                continue;
            }

            const string sql = """
                INSERT INTO Stores (Name, Description, TenantId, Created, IsDeleted)
                OUTPUT INSERTED.Id
                VALUES (@name, @description, @tenantId, SYSDATETIMEOFFSET(), 0);
                """;

            await using var command = new SqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("@name", assignment.TargetStoreName);
            command.Parameters.AddWithValue("@description", (object?)assignment.Source.Description ?? DBNull.Value);
            command.Parameters.AddWithValue("@tenantId", tenantId);

            var newStoreId = Convert.ToInt32(await command.ExecuteScalarAsync());
            storeMap[assignment.Source.Id] = newStoreId;
            createdStoreId = newStoreId;

            Console.WriteLine($"  Magaza acildi: '{assignment.TargetStoreName}' (Id {newStoreId})");
        }

        return (storeMap, createdStoreId);
    }

    private static async Task BulkInsertProductsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IReadOnlyList<ProductRow> rows
    )
    {
        using var table = BuildProductTable(rows);

        // KeepIdentity: Id'ler ShortCode'a girdigi icin sunucunun uretmesine birakilamaz.
        // CheckConstraints: SqlBulkCopy varsayilan olarak FK/CHECK kontrollerini ATLAR; acik
        // birakmak, yanlis bir StoreId veya CategoryId'nin sessizce yazilmasini onluyor.
        using var bulk = new SqlBulkCopy(
            connection,
            SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.CheckConstraints,
            transaction
        )
        {
            DestinationTableName = "dbo.Products",
            BatchSize = 1000,
            BulkCopyTimeout = 600,
        };

        foreach (DataColumn column in table.Columns)
            bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);

        await bulk.WriteToServerAsync(table);
    }

    private static DataTable BuildProductTable(IReadOnlyList<ProductRow> rows)
    {
        var table = new DataTable();

        table.Columns.Add("Id", typeof(int));
        table.Columns.Add("Code", typeof(string));
        table.Columns.Add("PricingMode", typeof(int));
        table.Columns.Add("MetalType", typeof(int));
        table.Columns.Add("Purity", typeof(int));
        table.Columns.Add("GrossWeight", typeof(decimal));
        table.Columns.Add("NetWeight", typeof(decimal));
        table.Columns.Add("Workmanship", typeof(decimal));
        table.Columns.Add("FixedCost", typeof(decimal));
        table.Columns.Add("FixedCostCurrency", typeof(int));
        table.Columns.Add("ProfitMargin", typeof(decimal));
        table.Columns.Add("State", typeof(int));
        table.Columns.Add("TrashedAt", typeof(DateTimeOffset));
        table.Columns.Add("IsPublic", typeof(bool));
        table.Columns.Add("ShortCode", typeof(string));
        table.Columns.Add("CustomBarcode", typeof(string));
        table.Columns.Add("Description", typeof(string));
        table.Columns.Add("TenantId", typeof(int));
        table.Columns.Add("StoreId", typeof(int));
        table.Columns.Add("CategoryId", typeof(int));
        table.Columns.Add("Created", typeof(DateTimeOffset));
        table.Columns.Add("CreatedBy", typeof(int));
        table.Columns.Add("LastModified", typeof(DateTimeOffset));
        table.Columns.Add("LastModifiedBy", typeof(int));
        table.Columns.Add("IsDeleted", typeof(bool));
        table.Columns.Add("DeletedAt", typeof(DateTimeOffset));
        table.Columns.Add("DeletedBy", typeof(int));
        table.Columns.Add("SoldAt", typeof(DateTimeOffset));
        table.Columns.Add("SoldByUserFullName", typeof(string));
        table.Columns.Add("SoldByUserId", typeof(int));
        table.Columns.Add("SoldCurrencyCode", typeof(int));
        table.Columns.Add("SoldPrice", typeof(decimal));
        table.Columns.Add("ProductName", typeof(string));
        table.Columns.Add("MeasurementValue", typeof(decimal));

        foreach (var row in rows)
        {
            table.Rows.Add(
                row.Id,
                row.Code,
                row.PricingMode,
                Db(row.MetalType),
                Db(row.Purity),
                Db(row.GrossWeight),
                Db(row.NetWeight),
                Db(row.Workmanship),
                Db(row.FixedCost),
                Db(row.FixedCostCurrency),
                row.ProfitMargin,
                row.State,
                Db(row.TrashedAt),
                row.IsPublic,
                Db(row.ShortCode),
                Db(row.CustomBarcode),
                Db(row.Description),
                row.TenantId,
                row.StoreId,
                row.CategoryId,
                row.Created,
                Db(row.CreatedBy),
                Db(row.LastModified),
                Db(row.LastModifiedBy),
                row.IsDeleted,
                Db(row.DeletedAt),
                Db(row.DeletedBy),
                Db(row.SoldAt),
                Db(row.SoldByUserFullName),
                Db(row.SoldByUserId),
                Db(row.SoldCurrencyCode),
                Db(row.SoldPrice),
                Db(row.ProductName),
                Db(row.MeasurementValue)
            );
        }

        return table;
    }

    private static object Db<T>(T? value)
        where T : struct => value.HasValue ? value.Value : DBNull.Value;

    private static object Db(string? value) => (object?)value ?? DBNull.Value;

    private async Task UpsertCountersAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        IReadOnlyDictionary<int, int> counters
    )
    {
        const string sql = """
            UPDATE ProductCodeCounters
               SET LastSequence = @sequence
             WHERE TenantId = @tenantId AND CategoryId = @categoryId;

            IF @@ROWCOUNT = 0
                INSERT INTO ProductCodeCounters (TenantId, CategoryId, LastSequence)
                VALUES (@tenantId, @categoryId, @sequence);
            """;

        foreach (var (categoryId, sequence) in counters)
        {
            await using var command = new SqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("@tenantId", tenantId);
            command.Parameters.AddWithValue("@categoryId", categoryId);
            command.Parameters.AddWithValue("@sequence", sequence);
            await command.ExecuteNonQueryAsync();
        }
    }

    /// <summary>
    /// Commit oncesi son kontrol. Herhangi biri tutmazsa cagiran taraf transaction'i geri alir,
    /// yani prod'da tek satir degismez.
    /// </summary>
    private async Task VerifyInvariantsAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        TargetState before,
        int firstId,
        int lastId,
        int expectedCount
    )
    {
        var range = $"Id BETWEEN {firstId} AND {lastId}";

        var checks = new (string Name, string Sql, int Expected)[]
        {
            (
                "eklenen satir sayisi",
                $"SELECT COUNT(*) FROM Products WHERE TenantId = {tenantId} AND {range}",
                expectedCount
            ),
            (
                "aralikta baska tenant yok",
                $"SELECT COUNT(*) FROM Products WHERE {range} AND TenantId <> {tenantId}",
                0
            ),
            (
                "diger tenantlarin urun sayisi degismedi",
                $"SELECT COUNT(*) FROM Products WHERE TenantId <> {tenantId}",
                before.OtherTenantProductCount
            ),
            (
                "hedef tenant toplam urun",
                $"SELECT COUNT(*) FROM Products WHERE TenantId = {tenantId}",
                before.ProductCount + expectedCount
            ),
            (
                "tenant icinde kod tekrari yok",
                $"SELECT COUNT(*) FROM (SELECT Code FROM Products WHERE TenantId = {tenantId} GROUP BY Code HAVING COUNT(*) > 1) d",
                0
            ),
            (
                "ShortCode tekrari yok",
                "SELECT COUNT(*) FROM (SELECT ShortCode FROM Products WHERE ShortCode IS NOT NULL AND IsDeleted = 0 GROUP BY ShortCode HAVING COUNT(*) > 1) d",
                0
            ),
            (
                "her urun hedef tenant'in magazasinda",
                $"SELECT COUNT(*) FROM Products p WHERE p.{range} AND NOT EXISTS (SELECT 1 FROM Stores s WHERE s.Id = p.StoreId AND s.TenantId = {tenantId})",
                0
            ),
            (
                "her satici hedef tenant'in kullanicisi",
                $"SELECT COUNT(*) FROM Products p WHERE p.{range} AND p.SoldByUserId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM AspNetUsers u WHERE u.Id = p.SoldByUserId AND u.TenantId = {tenantId})",
                0
            ),
            (
                "SoldAt >= Created",
                $"SELECT COUNT(*) FROM Products WHERE {range} AND SoldAt IS NOT NULL AND SoldAt < Created",
                0
            ),
            (
                "gelecege tarihli satir yok",
                $"SELECT COUNT(*) FROM Products WHERE {range} AND (Created > SYSDATETIMEOFFSET() OR SoldAt > SYSDATETIMEOFFSET())",
                0
            ),
            (
                "State ile SoldAt tutarli",
                $"SELECT COUNT(*) FROM Products WHERE {range} AND ((State = 4 AND SoldAt IS NULL) OR (State = 1 AND SoldAt IS NOT NULL))",
                0
            ),
        };

        var failures = new List<string>();

        foreach (var (name, sql, expected) in checks)
        {
            var actual = await connection.ScalarIntAsync(sql, transaction);
            var ok = actual == expected;
            Console.WriteLine($"  {(ok ? "OK  " : "HATA")}  {name}: {actual} (beklenen {expected})");
            if (!ok)
                failures.Add($"{name}: {actual} != {expected}");
        }

        if (failures.Count > 0)
            throw new InvalidOperationException("Degismezler tutmadi -> " + string.Join(" | ", failures));
    }

    /// <summary>Kosuyu geri alir: eklenen urunler, acilan magaza ve degistirilen sayaclar.</summary>
    public async Task UndoAsync(CloneState state)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        try
        {
            var range = $"Id BETWEEN {state.FirstProductId} AND {state.LastProductId}";

            var foreign = await connection.ScalarIntAsync(
                $"SELECT COUNT(*) FROM Products WHERE {range} AND TenantId <> {tenantId}",
                transaction
            );

            if (foreign > 0)
            {
                throw new InvalidOperationException(
                    $"DURDURULDU: {state.FirstProductId}-{state.LastProductId} araliginda baska tenant'a ait {foreign} satir var. Hicbir sey silinmedi."
                );
            }

            await ExecuteAsync(
                connection,
                transaction,
                $"DELETE FROM ProductImages WHERE ProductId BETWEEN {state.FirstProductId} AND {state.LastProductId};"
            );

            var deleted = await ExecuteAsync(
                connection,
                transaction,
                $"DELETE FROM Products WHERE TenantId = {tenantId} AND {range};"
            );

            Console.WriteLine($"  Silinen urun satiri: {deleted} (beklenen {state.ProductCount})");

            await RestoreCountersAsync(connection, transaction, state);

            if (state.CreatedStoreId is { } storeId)
            {
                var stillUsed = await connection.ScalarIntAsync(
                    $"SELECT COUNT(*) FROM Products WHERE StoreId = {storeId}",
                    transaction
                );

                if (stillUsed == 0)
                {
                    await ExecuteAsync(
                        connection,
                        transaction,
                        $"DELETE FROM Stores WHERE Id = {storeId} AND TenantId = {tenantId};"
                    );
                    Console.WriteLine($"  Acilan magaza silindi (Id {storeId}).");
                }
                else
                {
                    Console.WriteLine($"  Magaza {storeId} birakildi: hala {stillUsed} urun bagli.");
                }
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task RestoreCountersAsync(SqlConnection connection, SqlTransaction transaction, CloneState state)
    {
        // Kosu oncesi satiri olmayan kategorilerin sayaci da yoktu; onlari silmek dogru davranis.
        var keep = state.PreviousCountersByCategory.Keys;
        await ExecuteAsync(
            connection,
            transaction,
            keep.Count == 0
                ? $"DELETE FROM ProductCodeCounters WHERE TenantId = {tenantId};"
                : $"DELETE FROM ProductCodeCounters WHERE TenantId = {tenantId} AND CategoryId NOT IN ({string.Join(",", keep)});"
        );

        foreach (var (categoryId, sequence) in state.PreviousCountersByCategory)
        {
            const string sql = """
                UPDATE ProductCodeCounters SET LastSequence = @sequence
                 WHERE TenantId = @tenantId AND CategoryId = @categoryId;

                IF @@ROWCOUNT = 0
                    INSERT INTO ProductCodeCounters (TenantId, CategoryId, LastSequence)
                    VALUES (@tenantId, @categoryId, @sequence);
                """;

            await using var command = new SqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("@tenantId", tenantId);
            command.Parameters.AddWithValue("@categoryId", categoryId);
            command.Parameters.AddWithValue("@sequence", sequence);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task<int> ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 600 };
        return await command.ExecuteNonQueryAsync();
    }
}
