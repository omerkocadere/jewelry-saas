using System.Reflection;
using KuyumSmart.Application.Common.Extensions;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Subscriptions;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Users.GetProfile;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Transfers;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// The tenant filter is one equality, <c>TenantId = @tenant</c>: a tenant reads its own rows, and a scope that names no
/// tenant — <c>None</c>, or the platform without <c>AcrossTenants()</c> — reads no tenant's. The accounts take the same
/// comparison on their nullable column, so a scope with no tenant reads the platform's own accounts and no tenant's.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class FailClosedFilterTests(SqlServerFixture fixture)
{
    /// <summary>The SQL a tenant's read sends: the tenant compared by equality, with nothing beside it that lifts it.</summary>
    [Fact]
    public void Tenant_filter_is_one_equality()
    {
        using var db = ModelOnlyContext.Create(DataScope.Tenant(1));

        foreach (
            var sql in new[]
            {
                db.Products.ToQueryString(),
                db.TrackedOrders.ToQueryString(),
                ((IApplicationDbContext)db).Users.ToQueryString(),
            }
        )
        {
            Assert.Contains("[TenantId] = @", sql);
            Assert.DoesNotContain(" OR ", sql);
        }
    }

    /// <summary>
    /// Two tenants have rows; a scope that names neither — no one's, or the platform's without <c>AcrossTenants()</c> —
    /// reads none of either, in any tenant's table.
    /// </summary>
    [RequiresDockerTheory]
    [InlineData(DataScopeKind.None)]
    [InlineData(DataScopeKind.Platform)]
    public async Task A_scope_without_a_tenant_reads_no_tenants_rows(DataScopeKind kind)
    {
        var (tenant, other) = await TwoStockedTenantsAsync();
        try
        {
            await using var db = fixture.CreateContext(
                kind is DataScopeKind.None ? DataScope.None : DataScope.Platform
            );

            foreach (var type in TenantEntityTypes(db))
                Assert.True(await CountAsync(db, type) == 0, $"{type.Name} read rows in the {kind} scope");
        }
        finally
        {
            await ClearAsync(tenant, other);
        }
    }

    /// <summary>
    /// Every row a tenant reads, in every tenant's table and the accounts, is its own: another tenant's member and a
    /// platform account are both outside it. The tables a row of each tenant is seeded in are read for real: the
    /// tenant reads its own rows there, and the platform, reading across tenants, finds the other tenant's too — so a
    /// table whose filter is gone shows the other tenant's rows here, and none can pass for want of any.
    /// </summary>
    [RequiresDockerFact]
    public async Task Tenant_A_reads_none_of_tenant_B()
    {
        var (tenant, other) = await TwoStockedTenantsAsync();
        await TenantSeed.UserAsync(fixture, tenant, Roles.StoreStaff);
        await TenantSeed.UserAsync(fixture, other, Roles.StoreStaff);
        await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        try
        {
            await using var db = fixture.CreateContext(DataScope.Tenant(tenant));

            foreach (var type in TenantEntityTypes(db))
            {
                var tenants = await TenantIdsAsync(db, type);
                Assert.True(tenants.All(id => id == tenant), $"{type.Name} read tenants {string.Join(", ", tenants)}");
            }

            foreach (var type in SeededTypes)
                Assert.True(
                    (await TenantIdsAsync(db, type)).SequenceEqual([tenant]),
                    $"{type.Name} read none of its tenant's own rows"
                );

            await using (var platform = fixture.CreateContext(DataScope.Platform))
                foreach (var type in SeededTypes)
                {
                    var stored = await TenantIdsAcrossAsync(platform, type, tenant, other);
                    Assert.True(
                        stored.Order().SequenceEqual([tenant, other]),
                        $"{type.Name} holds no row of each tenant"
                    );
                }

            Assert.Equal([tenant], await db.Users.Select(u => u.TenantId).Distinct().ToListAsync());
            Assert.Equal(2, await db.Products.CountAsync());
        }
        finally
        {
            await ClearAsync(tenant, other);
        }
    }

    /// <summary>
    /// A SuperAdmin's request runs in the platform scope, where the accounts' filter reads <c>TenantId IS NULL</c>:
    /// their own account is one of those, so their profile loads.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_SuperAdmin_profile_loads()
    {
        var admin = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin, "Ada", "Lovelace");
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.Platform, IdentityHost.SessionOf(admin, Roles.SuperAdmin));
        var services = request.ServiceProvider;

        var profile = await new GetUserProfileQueryHandler(
            services.GetRequiredService<ICurrentUser>(),
            services.GetRequiredService<IApplicationDbContext>(),
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<ISubscriptionStatusService>(),
            services.GetRequiredService<IIdentityDirectory>()
        ).Handle(new GetUserProfileQuery(), default);

        Assert.True(profile.IsSuccess, profile.IsFailure ? profile.Error.Code : null);
        Assert.Equal(
            (admin.Id, "Ada Lovelace", (int?)null),
            (profile.Value.Id, profile.Value.FullName, profile.Value.TenantId)
        );
        Assert.Equal([Roles.SuperAdmin], profile.Value.Roles);
    }

    /// <summary>
    /// The accounts' filter compares a nullable column with the scope's tenant: the platform's null reads the
    /// platform's accounts, by <c>IS NULL</c>, and no tenant's.
    /// </summary>
    [RequiresDockerFact]
    public async Task Users_query_in_platform_sees_platform_users() =>
        await AssertReadsPlatformAccountsOnlyAsync(DataScope.Platform);

    /// <summary>
    /// A scope that names no one reads the accounts as the platform does: the platform's own (<c>TenantId IS NULL</c>)
    /// and no tenant's — spec §8.1, by EF's null semantics. Anonymous requests read accounts through the identity
    /// directory, never off this set.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_none_scope_reads_platform_accounts_only() =>
        await AssertReadsPlatformAccountsOnlyAsync(DataScope.None);

    private async Task AssertReadsPlatformAccountsOnlyAsync(DataScope scope)
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var platform = await IdentityHost.AccountAsync(fixture, null, Roles.SuperAdmin);
        var member = await IdentityHost.AccountAsync(fixture, tenant, Roles.TenantAdmin);
        await using var db = fixture.CreateContext(scope);
        var users = ((IApplicationDbContext)db).Users;

        var read = await users.Select(u => new { u.Id, u.TenantId }).ToListAsync();

        Assert.Contains(read, u => u.Id == platform.Id);
        Assert.DoesNotContain(read, u => u.Id == member.Id);
        Assert.All(read, u => Assert.Null(u.TenantId));
        Assert.Contains("[TenantId] IS NULL", users.ToQueryString());
    }

    /// <summary>
    /// The tables that hold a tenant's rows only under a parent (spec §8.5), the counters, and DHL's parcels and uploads
    /// (written by the upload alone, so no other seed fills them): a row of each tenant is
    /// seeded in every one, so the tenant's read of them is a read of rows.
    /// </summary>
    private static readonly Type[] SeededTypes =
    [
        typeof(ProductImage),
        typeof(InventoryStockDetail),
        typeof(InventoryStockProductSnapshot),
        typeof(InventoryStockParticipant),
        typeof(SubscriptionPeriod),
        typeof(CounterpartyTagLink),
        typeof(TrackedOrderEvent),
        typeof(TrackedOrderCall),
        typeof(OrderCatalogProductGroup),
        typeof(VaultUser),
        typeof(SaleDocumentItem),
        typeof(SaleDocumentTender),
        typeof(StockPurchaseLine),
        typeof(TransferRequestItem),
        typeof(ProductCodeCounter),
        typeof(SaleDocumentCounter),
        typeof(TrackedOrderCounter),
        typeof(DhlParcel),
        typeof(DhlUpload),
    ];

    /// <summary>
    /// Two tenants, each with pieces on a shelf of its own — rows of both in the products and stores — and a row of
    /// each in every table of <see cref="SeededTypes"/>, under a parent of its own tenant.
    /// </summary>
    private async Task<(int Tenant, int Other)> TwoStockedTenantsAsync()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var other = await TenantSeed.TenantAsync(fixture);
        await TenantSeed.ProductsAsync(fixture, tenant, 2);
        await TenantSeed.ProductsAsync(fixture, other, 1);
        foreach (var each in new[] { tenant, other })
        {
            var user = await TenantSeed.UserAsync(fixture, each, Roles.StoreStaff);
            await using var db = fixture.CreateContext(DataScope.Platform);
            await db.Database.ExecuteSqlRawAsync(
                ChildRowsSql,
                new SqlParameter("@t", each),
                new SqlParameter("@user", user),
                new SqlParameter("@key", Guid.NewGuid().ToString("N"))
            );
        }
        return (tenant, other);
    }

    /// <summary>
    /// A row of the tenant in each child table and counter, written as SQL so the filter under test plays no part in
    /// the seeding: each child under a parent of the tenant, the parents beside the tenant's first piece and its store.
    /// </summary>
    private const string ChildRowsSql = """
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @now datetimeoffset = SYSDATETIMEOFFSET();
        DECLARE @product int, @store int, @category int;
        SELECT TOP (1) @product = Id, @store = StoreId, @category = CategoryId
        FROM Products WHERE TenantId = @t ORDER BY Id;
        DECLARE @scan int, @vault int, @plan int, @subscription int, @customer int, @tag int, @order int, @kind int,
                @group int, @catalog int, @fis int, @purchase int, @transfer int;

        INSERT INTO ProductImages (TenantId, ProductId, ImageKey, OriginalFileName, Created)
        VALUES (@t, @product, CONCAT(N'matrix/', @key), N'kolye.jpg', @now);

        INSERT INTO InventoryStocks (TenantId, StoreId, StoreName, Created, ScanType)
        VALUES (@t, @store, N'Raf', @now, 1);
        SET @scan = SCOPE_IDENTITY();
        INSERT INTO InventoryStockDetails (TenantId, InventoryStockId, ProductId, Created)
        VALUES (@t, @scan, @product, @now);
        INSERT INTO InventoryStockProductSnapshots (TenantId, InventoryStockId, ProductId, StoreId, StoreName, Kind,
                                                    Code, CategoryId, CategoryName, MetalType, Purity, State)
        VALUES (@t, @scan, @product, @store, N'Raf', 1, N'P', @category, N'Kategori', 0, 22, 1);
        INSERT INTO InventoryStockParticipants (TenantId, InventoryStockId, UserId, JoinedAt)
        VALUES (@t, @scan, @user, @now);

        INSERT INTO Vaults (TenantId, Name, IsActive, IsStoreDefault, Created, IsDeleted, StoreId)
        VALUES (@t, N'Kasa', 1, 0, @now, 0, @store);
        SET @vault = SCOPE_IDENTITY();
        INSERT INTO VaultUsers (TenantId, VaultId, UserId, AssignedAt) VALUES (@t, @vault, @user, @now);

        INSERT INTO SubscriptionPlans (Name, EnabledModules, IsActive, Created)
        VALUES (CONCAT(N'Plan ', @key), 1, 1, @now);
        SET @plan = SCOPE_IDENTITY();
        INSERT INTO Subscriptions (TenantId, PlanId, BillingCycle, StartedAt, SeatCount, CancelAtPeriodEnd, Created)
        VALUES (@t, @plan, 1, '2026-10-01', 1, 0, @now);
        SET @subscription = SCOPE_IDENTITY();
        INSERT INTO SubscriptionPeriods (TenantId, SubscriptionId, PeriodStart, PeriodEnd, GracePeriodEnd, Amount,
                                         PlanIdSnapshot, EnabledModulesSnapshot, SeatCountSnapshot, IsTrial, Created)
        VALUES (@t, @subscription, '2026-10-01', '2026-10-31', '2026-11-07', 0, @plan, 1, 1, 1, @now);

        INSERT INTO Counterparties (TenantId, FullName, NameSearchKey, Type, Role, MarketingConsent,
                                    Identity_IsForeignNational, Representative_Details_IsForeignNational, Created,
                                    IsDeleted)
        VALUES (@t, N'Ayşe Yılmaz', N'ayse yilmaz', 1, 1, 0, 0, 0, @now, 0);
        SET @customer = SCOPE_IDENTITY();
        INSERT INTO CounterpartyTags (TenantId, Name, NameKey, Created, IsDeleted) VALUES (@t, N'VIP', N'vip', @now, 0);
        SET @tag = SCOPE_IDENTITY();
        INSERT INTO CounterpartyTagLinks (TenantId, CounterpartyId, CounterpartyTagId) VALUES (@t, @customer, @tag);

        INSERT INTO TrackedOrders (TenantId, Number, Channel, Kind, Status, OrderedAt, CustomerName, Phone, City,
                                   District, AddressLine, CustomerOrderCount, CustomerKey, ShippingFee, Total,
                                   IsUrgent, LastActivityAt, CustomerSearchKey, PhoneSearchKey, NumberSearchKey,
                                   Created)
        VALUES (@t, 1, 1, 1, 1, @now, N'Ayşe Yılmaz', N'5550000000', N'İstanbul',
                N'Kadıköy', N'Moda', 1, N'5550000000', 0, 0,
                0, @now, N'ayse yilmaz', N'5550000000', N'1', @now);
        SET @order = SCOPE_IDENTITY();
        INSERT INTO TrackedOrderEvents (TenantId, TrackedOrderId, Kind, At, Created) VALUES (@t, @order, 1, @now, @now);
        INSERT INTO TrackedOrderCalls (TenantId, TrackedOrderId, CalledAt, Created) VALUES (@t, @order, @now, @now);
        INSERT INTO DhlParcels (TenantId, TrackingNumber, ShippedOn, RecipientName, City, SearchKey, DoorAmount,
                                StatusText, ShortStatus, Step, SeenAt, Created)
        VALUES (@t, LEFT(@key, 20), '2026-11-02', N'AYŞE YILMAZ', N'İSTANBUL', N'ayse yilmaz|istanbul', 0,
                N'Transfer Aşamasında', N'Yolda', 1, @now, @now);
        INSERT INTO DhlUploads (TenantId, FileName, Rows, Tied, Updated, Waiting, Dismissed, Skipped, Unreadable, LastRefusedShipDay, Created)
        VALUES (@t, N'dhl.xls', 1, 0, 0, 1, 0, 0, 0, '2026-10-15', @now);

        INSERT INTO OrderProductKinds (TenantId, Name, SortOrder, Created) VALUES (@t, N'Kolye', 1, @now);
        SET @kind = SCOPE_IDENTITY();
        INSERT INTO OrderProductGroups (TenantId, KindId, Name, SortOrder, Created) VALUES (@t, @kind, N'Eş', 1, @now);
        SET @group = SCOPE_IDENTITY();
        INSERT INTO OrderCatalogProducts (TenantId, ExternalProductId, Name, IsActive, SearchKey, Created, Variants)
        VALUES (@t, @key, N'Kolye', 1, N'kolye', @now, N'[]');
        SET @catalog = SCOPE_IDENTITY();
        INSERT INTO OrderCatalogProductGroups (TenantId, ProductId, GroupId) VALUES (@t, @catalog, @group);

        INSERT INTO SaleDocuments (TenantId, DocumentNo, Status, StoreId, VaultId, Currency, ItemsTotal, TendersTotal,
                                   CurrentAccountAmount, CurrentAccountUnitAmount, PureGoldOut, PureGoldIn,
                                   IsProfitUncomputed, OccurredAt, SellerFullName, IdentificationAmountTry,
                                   IdentificationSide, IdentificationThresholdTry, Created)
        VALUES (@t, N'F-1', 2, @store, @vault, 1, 0, 0, 0, 0, 0, 0, 0, @now, N'Satıcı', 0, 0, 0, @now);
        SET @fis = SCOPE_IDENTITY();
        INSERT INTO SaleDocumentItems (TenantId, SaleDocumentId, Quantity, UnitPrice, LineTotal, PureGoldGrams,
                                       ProductId)
        VALUES (@t, @fis, 1, 1, 1, 0, @product);
        INSERT INTO SaleDocumentTenders (TenantId, SaleDocumentId, TenderKind, Kind, Quantity, UnitPrice, LineAmount,
                                         PureGoldGrams, ChargedAmount, NetAmount, SettledQuantity)
        VALUES (@t, @fis, 1, 1, 1, 1, 1, 0, 1, 1, 1);
        INSERT INTO SaleDocumentProfits (TenantId, SaleDocumentId, Unit, Amount) VALUES (@t, @fis, 1, 1);

        INSERT INTO StockPurchases (TenantId, Status, StoreId, VaultId, CounterpartyId, OccurredAt,
                                    RecordedByFullName, Created)
        VALUES (@t, 1, @store, @vault, @customer, @now, N'Satıcı', @now);
        SET @purchase = SCOPE_IDENTITY();
        INSERT INTO StockPurchaseLines (TenantId, StockPurchaseId, Purity, Grams, LabourRate, LabourUnit, FineGrams,
                                        LabourAmount)
        VALUES (@t, @purchase, 22, 1, 0, 1, 1, 0);

        INSERT INTO TransferRequests (TenantId, SourceStoreId, TargetStoreId, Status, Created, IsDeleted)
        VALUES (@t, @store, @store, 1, @now, 0);
        SET @transfer = SCOPE_IDENTITY();
        INSERT INTO TransferRequestItems (TenantId, TransferRequestId, ProductId, ProductCode)
        VALUES (@t, @transfer, @product, N'P');

        INSERT INTO ProductCodeCounters (TenantId, CategoryId, LastSequence) VALUES (@t, @category, 1);
        INSERT INTO SaleDocumentCounters (TenantId, Year, LastSequence) VALUES (@t, 2026, 1);
        INSERT INTO TrackedOrderCounters (TenantId, LastNumber) VALUES (@t, 1);
        COMMIT TRANSACTION;
        """;

    /// <summary>
    /// Takes away what <see cref="TwoStockedTenantsAsync"/> seeded: the parents with what hangs off them, the plans the
    /// subscriptions were on, the reads and frozen rows a count keeps without a cascade, then the shelves.
    /// </summary>
    private async Task ClearAsync(int tenant, int other)
    {
        await using (var db = fixture.CreateContext(DataScope.Platform))
            await db.Database.ExecuteSqlRawAsync(
                """
                DELETE FROM SaleDocuments WHERE TenantId IN (@a, @b);
                DELETE FROM StockPurchases WHERE TenantId IN (@a, @b);
                DELETE FROM TransferRequests WHERE TenantId IN (@a, @b);
                DELETE FROM Vaults WHERE TenantId IN (@a, @b);
                DELETE FROM TrackedOrders WHERE TenantId IN (@a, @b);
                DELETE FROM DhlParcels WHERE TenantId IN (@a, @b);
                DELETE FROM DhlUploads WHERE TenantId IN (@a, @b);
                DELETE FROM OrderCatalogProducts WHERE TenantId IN (@a, @b);
                DELETE FROM OrderProductGroups WHERE TenantId IN (@a, @b);
                DELETE FROM OrderProductKinds WHERE TenantId IN (@a, @b);
                DELETE FROM Counterparties WHERE TenantId IN (@a, @b);
                DELETE FROM CounterpartyTags WHERE TenantId IN (@a, @b);
                DECLARE @plans TABLE (Id int NOT NULL);
                INSERT INTO @plans SELECT PlanId FROM Subscriptions WHERE TenantId IN (@a, @b);
                DELETE FROM SubscriptionPeriods WHERE TenantId IN (@a, @b);
                DELETE FROM Subscriptions WHERE TenantId IN (@a, @b);
                DELETE FROM SubscriptionPlans WHERE Id IN (SELECT Id FROM @plans);
                DELETE FROM InventoryStockDetails WHERE TenantId IN (@a, @b);
                DELETE FROM InventoryStockProductSnapshots WHERE TenantId IN (@a, @b);
                DELETE FROM ProductCodeCounters WHERE TenantId IN (@a, @b);
                DELETE FROM SaleDocumentCounters WHERE TenantId IN (@a, @b);
                DELETE FROM TrackedOrderCounters WHERE TenantId IN (@a, @b);
                """,
                new SqlParameter("@a", tenant),
                new SqlParameter("@b", other)
            );
        await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
    }

    /// <summary>Every tenant's entity of the model: each <c>DbSet</c> of <see cref="IApplicationDbContext"/> and any other.</summary>
    private static IEnumerable<Type> TenantEntityTypes(ApplicationDbContext db) =>
        db
            .Model.GetEntityTypes()
            .Where(t => !t.IsOwned() && typeof(ITenantEntity).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .Distinct();

    private static Task<int> CountAsync(ApplicationDbContext db, Type type) =>
        (Task<int>)Generic(nameof(CountOfAsync), type).Invoke(null, [db])!;

    private static Task<List<int>> TenantIdsAsync(ApplicationDbContext db, Type type) =>
        (Task<List<int>>)Generic(nameof(TenantIdsOfAsync), type).Invoke(null, [db])!;

    private static Task<List<int>> TenantIdsAcrossAsync(ApplicationDbContext db, Type type, int tenant, int other) =>
        (Task<List<int>>)Generic(nameof(TenantIdsAcrossOfAsync), type).Invoke(null, [db, tenant, other])!;

    private static MethodInfo Generic(string name, Type type) =>
        typeof(FailClosedFilterTests)
            .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type);

    private static Task<int> CountOfAsync<T>(ApplicationDbContext db)
        where T : class, ITenantEntity => db.Set<T>().CountAsync();

    private static Task<List<int>> TenantIdsOfAsync<T>(ApplicationDbContext db)
        where T : class, ITenantEntity => db.Set<T>().Select(e => e.TenantId).Distinct().ToListAsync();

    /// <summary>The two tenants' rows of a table as the platform reads them, across tenants.</summary>
    private static Task<List<int>> TenantIdsAcrossOfAsync<T>(ApplicationDbContext db, int tenant, int other)
        where T : class, ITenantEntity =>
        db.Set<T>()
            .AcrossTenants()
            .Where(e => e.TenantId == tenant || e.TenantId == other)
            .Select(e => e.TenantId)
            .Distinct()
            .ToListAsync();
}
