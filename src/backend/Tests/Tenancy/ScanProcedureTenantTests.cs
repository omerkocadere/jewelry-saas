using System.Text.Json;
using System.Text.RegularExpressions;
using KuyumSmart.Application.InventoryStocks.StartQrScan;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// A count's rows are written by hand-written SQL as well as by EF: the device's procedures
/// (<c>RFID_SPs.sql</c>), the QR close (<c>QR_SPs.sql</c>) and the QR open's bulk insert. Each one writes the scan's
/// tenant on every row it adds, so the database's key to the scan holds and the rows are the tenant's to read.
/// </summary>
/// <remarks>
/// The fixture builds its schema from the model, so the procedures are created here from the repository's scripts —
/// the text the migrations deploy, held equal to it by <c>ProcedureScriptsTests</c>.
/// </remarks>
[Collection(SqlServerCollection.Name)]
public partial class ScanProcedureTenantTests(SqlServerFixture fixture)
{
    /// <summary>
    /// The device opens a count of a store and closes it with two tags: one piece of the store, one of another store of
    /// the tenant. The baseline, the operator, both reads and the surplus row are all the tenant's.
    /// </summary>
    [RequiresDockerFact]
    public async Task An_RFID_count_writes_every_row_under_the_scans_tenant()
    {
        var shelf = await ShelfAsync();
        try
        {
            await CreateProceduresAsync("RFID_SPs.sql");
            await using var connection = await OpenAsync();

            var scan = await ScalarAsync(
                connection,
                "EXEC RFID_GetProductSnapshot @DeviceId = 'test', @TenantId = @t, @StoreId = @s, @UserId = @u",
                ("@t", shelf.Tenant),
                ("@s", shelf.Store),
                ("@u", shelf.User)
            );
            await ExecAsync(
                connection,
                "EXEC RFID_InsInventoryStock @DeviceId = 'test', @id = @id, @tagsJson = @tags",
                ("@id", scan),
                (
                    "@tags",
                    JsonSerializer.Serialize(
                        new[]
                        {
                            new { Epc = Epc(shelf.Tenant, shelf.Counted[0]), Count = 1 },
                            new { Epc = Epc(shelf.Tenant, shelf.Elsewhere), Count = 2 },
                        }
                    )
                )
            );

            await AssertRowsAsync(connection, "InventoryStockProductSnapshots", scan, 3, shelf.Tenant);
            await AssertRowsAsync(connection, "InventoryStockDetails", scan, 2, shelf.Tenant);
            await AssertRowsAsync(connection, "InventoryStockParticipants", scan, 1, shelf.Tenant);
        }
        finally
        {
            await ClearAsync(shelf.Tenant);
        }
    }

    /// <summary>
    /// A QR count opened by the app, a piece of another store read into it, and the count closed: the baseline the
    /// open wrote and the surplus row the close wrote are the tenant's.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_QR_count_writes_every_row_under_the_scans_tenant()
    {
        var shelf = await ShelfAsync();
        try
        {
            await CreateProceduresAsync("QR_SPs.sql");
            var counter = new FakeCurrentUser { TenantId = shelf.Tenant, UserId = shelf.User };
            int scan;
            await using (var db = fixture.CreateContext(counter))
            {
                var opened = await new StartQrScanCommandHandler(db, counter).Handle(
                    new StartQrScanCommand(shelf.Store),
                    CancellationToken.None
                );
                Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
                scan = opened.Value;
                db.InventoryStockDetails.Add(
                    new InventoryStockDetail { InventoryStockId = scan, ProductId = shelf.Elsewhere }
                );
                await db.SaveChangesAsync();
            }

            await using var connection = await OpenAsync();
            await ExecAsync(
                connection,
                "EXEC QR_FinalizeInventoryStock @ScanId = @id, @TenantId = @t, @UserId = @u",
                ("@id", scan),
                ("@t", shelf.Tenant),
                ("@u", shelf.User)
            );

            await AssertRowsAsync(connection, "InventoryStockProductSnapshots", scan, 3, shelf.Tenant);
            await AssertRowsAsync(connection, "InventoryStockDetails", scan, 1, shelf.Tenant);

            // Closed under its own tenant: the baseline frozen at the close, and the buckets: neither piece of the
            // store was read (missing), the one of another store was (surplus).
            Assert.Equal(
                (int)InventoryStockStatus.Closed,
                await ScalarAsync(connection, "SELECT Status FROM InventoryStocks WHERE Id = @id", ("@id", scan))
            );
            Assert.Equal(
                2,
                await ScalarAsync(
                    connection,
                    "SELECT COUNT(*) FROM InventoryStockProductSnapshots "
                        + "WHERE InventoryStockId = @id AND Kind = 1 AND StateAtClose = 1",
                    ("@id", scan)
                )
            );
            Assert.Equal(
                "stock 2, found 0, missing 2, surplus 1, read 1, changed 0",
                await TextAsync(
                    connection,
                    "SELECT CONCAT('stock ', StockAtCount, ', found ', FoundCount, ', missing ', MissingCount, "
                        + "', surplus ', SurplusCount, ', read ', TagsScanned, ', changed ', StateChangedCount) "
                        + "FROM InventoryStocks WHERE Id = @id",
                    ("@id", scan)
                )
            );
        }
        finally
        {
            await ClearAsync(shelf.Tenant);
        }
    }

    /// <summary>
    /// A count of one tenant cannot read another tenant's piece: the read is held to the piece by the pair, so the
    /// database refuses it whatever wrote it — and no close can then turn it into a Surplus row of the wrong tenant.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_count_cannot_read_another_tenants_piece()
    {
        var shelf = await ShelfAsync();
        var other = await TenantSeed.TenantAsync(fixture);
        var theirs = (await TenantSeed.ProductsAsync(fixture, other, 1))[0];
        try
        {
            var counter = new FakeCurrentUser { TenantId = shelf.Tenant, UserId = shelf.User };
            await using var db = fixture.CreateContext(counter);
            var opened = await new StartQrScanCommandHandler(db, counter).Handle(
                new StartQrScanCommand(shelf.Store),
                CancellationToken.None
            );
            Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
            db.InventoryStockDetails.Add(
                new InventoryStockDetail { InventoryStockId = opened.Value, ProductId = theirs }
            );

            var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            Assert.Equal(547, Assert.IsType<SqlException>(refused.InnerException).Number);
        }
        finally
        {
            await ClearAsync(shelf.Tenant);
            await TenantSeed.ClearShelvesAsync(fixture, other);
        }
    }

    /// <summary>
    /// A close one of whose statements fails goes whole: the count stays open, its baseline as the open froze it,
    /// rather than half closed. Here the last statement fails — two pieces of six tonnes each overflow the count's
    /// weight total — after the first has frozen every piece's state at the close.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_QR_close_whose_statement_fails_leaves_the_count_open()
    {
        var shelf = await ShelfAsync();
        try
        {
            await CreateProceduresAsync("QR_SPs.sql");
            await using (var heavy = await OpenAsync())
                await ExecAsync(
                    heavy,
                    "UPDATE Products SET GrossWeight = 6000000 WHERE Id IN (@a, @b)",
                    ("@a", shelf.Counted[0]),
                    ("@b", shelf.Counted[1])
                );
            var counter = new FakeCurrentUser { TenantId = shelf.Tenant, UserId = shelf.User };
            int scan;
            await using (var db = fixture.CreateContext(counter))
            {
                var opened = await new StartQrScanCommandHandler(db, counter).Handle(
                    new StartQrScanCommand(shelf.Store),
                    CancellationToken.None
                );
                Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
                scan = opened.Value;
            }

            await using var connection = await OpenAsync();
            var refused = await Assert.ThrowsAsync<SqlException>(() =>
                ExecAsync(
                    connection,
                    "EXEC QR_FinalizeInventoryStock @ScanId = @id, @TenantId = @t, @UserId = @u",
                    ("@id", scan),
                    ("@t", shelf.Tenant),
                    ("@u", shelf.User)
                )
            );

            // Arithmetic overflow converting the weight total to the count's column.
            Assert.Equal(8115, refused.Number);
            Assert.Equal(
                (int)InventoryStockStatus.Open,
                await ScalarAsync(connection, "SELECT Status FROM InventoryStocks WHERE Id = @id", ("@id", scan))
            );
            Assert.Equal(
                0,
                await ScalarAsync(
                    connection,
                    "SELECT COUNT(*) FROM InventoryStockProductSnapshots "
                        + "WHERE InventoryStockId = @id AND StateAtClose IS NOT NULL",
                    ("@id", scan)
                )
            );
        }
        finally
        {
            await ClearAsync(shelf.Tenant);
        }
    }

    /// <summary>
    /// A close asked under another tenant than the count's changes nothing: every statement of the close names the
    /// tenant it was handed, so the count stays open, its baseline unfrozen, and no Surplus row is written.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_QR_close_asked_under_another_tenant_changes_nothing()
    {
        var shelf = await ShelfAsync();
        var other = await TenantSeed.TenantAsync(fixture);
        try
        {
            await CreateProceduresAsync("QR_SPs.sql");
            var counter = new FakeCurrentUser { TenantId = shelf.Tenant, UserId = shelf.User };
            int scan;
            await using (var db = fixture.CreateContext(counter))
            {
                var opened = await new StartQrScanCommandHandler(db, counter).Handle(
                    new StartQrScanCommand(shelf.Store),
                    CancellationToken.None
                );
                Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
                scan = opened.Value;
                db.InventoryStockDetails.Add(
                    new InventoryStockDetail { InventoryStockId = scan, ProductId = shelf.Elsewhere }
                );
                await db.SaveChangesAsync();
            }

            await using var connection = await OpenAsync();
            await ExecAsync(
                connection,
                "EXEC QR_FinalizeInventoryStock @ScanId = @id, @TenantId = @t, @UserId = @u",
                ("@id", scan),
                ("@t", other),
                ("@u", shelf.User)
            );

            Assert.Equal(
                (int)InventoryStockStatus.Open,
                await ScalarAsync(connection, "SELECT Status FROM InventoryStocks WHERE Id = @id", ("@id", scan))
            );
            Assert.Equal(
                0,
                await ScalarAsync(
                    connection,
                    "SELECT COUNT(*) FROM InventoryStockProductSnapshots "
                        + "WHERE InventoryStockId = @id AND (StateAtClose IS NOT NULL OR Kind = 2)",
                    ("@id", scan)
                )
            );
        }
        finally
        {
            await ClearAsync(shelf.Tenant);
            await TenantSeed.ClearShelvesAsync(fixture, other);
        }
    }

    /// <summary>A tenant and its counter, two active pieces in the store counted and one in another store.</summary>
    private async Task<Shelf> ShelfAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var user = await TenantSeed.UserAsync(fixture, tenant, Roles.TenantAdmin);
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        var category = await db.Categories.FirstOrDefaultAsync() ?? new Category { Code = "TNC", Name = "Tenancy" };
        var counted = new Store { TenantId = tenant, Name = "Vitrin" };
        var elsewhere = new Store { TenantId = tenant, Name = "Depo" };
        Product Piece(Store store) =>
            new()
            {
                TenantId = tenant,
                Store = store,
                Category = category,
                Code = $"S{Guid.NewGuid():N}"[..ProductCodeRules.MaxLength],
                State = ProductState.Active,
                MetalType = MetalType.Gold,
                Purity = Karat.Karat22,
                GrossWeight = 4.2m,
                NetWeight = 4m,
            };
        var pieces = new[] { Piece(counted), Piece(counted), Piece(elsewhere) };
        db.Products.AddRange(pieces);
        await db.SaveChangesAsync();
        return new Shelf(tenant, user, counted.Id, [pieces[0].Id, pieces[1].Id], pieces[2].Id);
    }

    /// <summary>The tag the device reads off a piece: <c>4B535 {tenant:D5} 0000 {piece:D10}</c>.</summary>
    private static string Epc(int tenant, int product) => $"4B535{tenant:D5}0000{product:D10}";

    /// <summary>The scripts' procedures, created batch by batch as a client that understands <c>GO</c> would.</summary>
    private async Task CreateProceduresAsync(string script)
    {
        var path = Path.Combine(RepositoryRoot.Path, "src", "backend", "Infrastructure", "Data", "Scripts", script);
        await using var connection = await OpenAsync();
        foreach (var batch in BatchSeparator().Split(await File.ReadAllTextAsync(path)))
            if (!string.IsNullOrWhiteSpace(batch))
                await ExecAsync(connection, batch);
    }

    /// <summary>
    /// The scan has <paramref name="rows"/> rows in <paramref name="table"/>, every one stored under
    /// <paramref name="tenant"/>.
    /// </summary>
    private static async Task AssertRowsAsync(SqlConnection connection, string table, int scan, int rows, int tenant)
    {
        Assert.Equal(
            rows,
            await ScalarAsync(connection, $"SELECT COUNT(*) FROM {table} WHERE InventoryStockId = @id", ("@id", scan))
        );
        var tenants = new List<int>();
        await using var select = Command(
            connection,
            $"SELECT DISTINCT TenantId FROM {table} WHERE InventoryStockId = @id",
            [("@id", scan)]
        );
        await using var reader = await select.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            tenants.Add(reader.GetInt32(0));
        Assert.Equal([tenant], tenants);
    }

    /// <summary>A count's reads and its frozen rows first: the keys to the count are not cascades.</summary>
    private async Task ClearAsync(int tenant)
    {
        await using var connection = await OpenAsync();
        foreach (var table in new[] { "InventoryStockDetails", "InventoryStockProductSnapshots" })
            await ExecAsync(
                connection,
                $"DELETE x FROM {table} x JOIN InventoryStocks s ON s.Id = x.InventoryStockId WHERE s.TenantId = @t",
                ("@t", tenant)
            );
        await TenantSeed.ClearShelvesAsync(fixture, tenant);
    }

    private async Task<SqlConnection> OpenAsync()
    {
        var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecAsync(SqlConnection connection, string sql, params (string Name, object Value)[] args)
    {
        await using var command = Command(connection, sql, args);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> ScalarAsync(
        SqlConnection connection,
        string sql,
        params (string Name, object Value)[] args
    )
    {
        await using var command = Command(connection, sql, args);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task<string> TextAsync(
        SqlConnection connection,
        string sql,
        params (string Name, object Value)[] args
    )
    {
        await using var command = Command(connection, sql, args);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? string.Empty;
    }

    private static SqlCommand Command(SqlConnection connection, string sql, (string Name, object Value)[] args)
    {
        var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in args)
            command.Parameters.AddWithValue(name, value);
        return command;
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex BatchSeparator();

    private sealed record Shelf(int Tenant, int User, int Store, int[] Counted, int Elsewhere);
}
