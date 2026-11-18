using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Common.Services;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Application.Subscriptions.Create;
using KuyumSmart.Application.Subscriptions.RecordPayment;
using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Transfers;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Infrastructure.Identity;
using KuyumSmart.Tests.TestSupport;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Tenancy;

/// <summary>
/// Every table that holds a tenant's rows carries the tenant itself (spec §8.5): a child row is filtered on its own
/// column, not only through its parent. The database holds a row to the tenant of each tenant row it points at by the
/// pair its foreign key is made of, but for the keys <see cref="KeysOutsideThePair"/> lists with their reasons.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class TenantOwnedTablesTests(SqlServerFixture fixture)
{
    /// <summary>
    /// ASP.NET Identity's rows of an account — its roles, claims, logins and tokens. Reached only by the user's id
    /// through <c>UserManager</c>, and holding no business data (spec §8.5).
    /// </summary>
    private static readonly Type[] IdentityRows =
    [
        typeof(IdentityUserRole<int>),
        typeof(IdentityUserClaim<int>),
        typeof(IdentityUserLogin<int>),
        typeof(IdentityUserToken<int>),
    ];

    private static readonly SubscriptionOptions Terms = new()
    {
        GracePeriodDays = 7,
        SuspensionPeriodDays = 30,
        DefaultTrialDays = 14,
    };

    private static readonly FixedTimeProvider Clock = new(new DateTimeOffset(2026, 10, 30, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// A row whose foreign key to a tenant's row cannot be empty is that tenant's row too, and so is a row held the
    /// same way to it: every such table is a tenant entity, filtered on its own column. A table with a tenant column is
    /// one as well. Only Identity's rows of an account are left to it.
    /// </summary>
    /// <remarks>
    /// "Cannot be empty" is the column, not EF's relationship: a child of a soft-deletable parent is optional at the
    /// model level, so an Include from it stays a LEFT JOIN that keeps a binned parent's children
    /// (docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md), and its column is still NOT NULL. An owned type is read
    /// only with its owner, whose filter is therefore its own; its table carries the tenant in the key to its owner.
    /// </remarks>
    [Fact]
    public void Every_table_holding_tenant_rows_is_a_tenant_entity()
    {
        using var db = ModelOnlyContext.Create();
        var holding = TablesHoldingTenantRows(db.Model);

        AssertNone(
            "reach a tenant's row and are no tenant entity",
            holding.Where(t => !t.IsOwned() && !IsTenants(t) && !IdentityRows.Contains(t.ClrType))
        );
        AssertNone(
            "are owned without the tenant in the key to their owner",
            holding.Where(t =>
                t.IsOwned() && t.FindOwnership()!.Properties.All(p => p.Name != nameof(ITenantEntity.TenantId))
            )
        );
        AssertNone(
            "have a tenant column and are no tenant entity",
            db.Model.GetEntityTypes()
                .Where(t => !t.IsOwned() && t.FindProperty(nameof(ITenantEntity.TenantId)) is not null && !IsTenants(t))
        );
        // Each one excused is still reached: a name left behind by a table that is gone excuses nothing.
        Assert.Equal(
            IdentityRows.Select(t => t.Name).Order(),
            holding.Select(t => t.ClrType).Where(IdentityRows.Contains).Select(t => t.Name).Order()
        );
    }

    /// <summary>
    /// Each key by which a child table is held to its parent — a link table to both of its parents: the parent's id,
    /// and the row's tenant with it.
    /// </summary>
    /// <remarks>The delete behaviour each key had as a single column, kept.</remarks>
    private static readonly (Type Child, Type Parent, string Key, DeleteBehavior OnDelete)[] OwningKeys =
    [
        (
            typeof(CounterpartyTagLink),
            typeof(Counterparty),
            nameof(CounterpartyTagLink.CounterpartyId),
            DeleteBehavior.Cascade
        ),
        (
            typeof(CounterpartyTagLink),
            typeof(CounterpartyTag),
            nameof(CounterpartyTagLink.CounterpartyTagId),
            DeleteBehavior.ClientSetNull
        ),
        (
            typeof(InventoryStockDetail),
            typeof(InventoryStock),
            nameof(InventoryStockDetail.InventoryStockId),
            DeleteBehavior.ClientSetNull
        ),
        (
            typeof(InventoryStockParticipant),
            typeof(InventoryStock),
            nameof(InventoryStockParticipant.InventoryStockId),
            DeleteBehavior.Cascade
        ),
        (
            typeof(InventoryStockProductSnapshot),
            typeof(InventoryStock),
            nameof(InventoryStockProductSnapshot.InventoryStockId),
            DeleteBehavior.ClientSetNull
        ),
        (
            typeof(OrderCatalogProductGroup),
            typeof(OrderCatalogProduct),
            nameof(OrderCatalogProductGroup.ProductId),
            DeleteBehavior.Cascade
        ),
        (
            typeof(OrderCatalogProductGroup),
            typeof(OrderProductGroup),
            nameof(OrderCatalogProductGroup.GroupId),
            DeleteBehavior.Restrict
        ),
        (typeof(ProductImage), typeof(Product), nameof(ProductImage.ProductId), DeleteBehavior.ClientSetNull),
        (
            typeof(SaleDocumentItem),
            typeof(SaleDocument),
            nameof(SaleDocumentItem.SaleDocumentId),
            DeleteBehavior.Cascade
        ),
        (typeof(SaleProfitAmount), typeof(SaleDocument), "SaleDocumentId", DeleteBehavior.Cascade),
        (
            typeof(SaleDocumentTender),
            typeof(SaleDocument),
            nameof(SaleDocumentTender.SaleDocumentId),
            DeleteBehavior.Cascade
        ),
        (
            typeof(StockPurchaseLine),
            typeof(StockPurchase),
            nameof(StockPurchaseLine.StockPurchaseId),
            DeleteBehavior.Cascade
        ),
        (
            typeof(SubscriptionPeriod),
            typeof(Subscription),
            nameof(SubscriptionPeriod.SubscriptionId),
            DeleteBehavior.ClientSetNull
        ),
        (
            typeof(TrackedOrderCall),
            typeof(TrackedOrder),
            nameof(TrackedOrderCall.TrackedOrderId),
            DeleteBehavior.Cascade
        ),
        (
            typeof(TrackedOrderEvent),
            typeof(TrackedOrder),
            nameof(TrackedOrderEvent.TrackedOrderId),
            DeleteBehavior.Cascade
        ),
        (
            typeof(TransferRequestItem),
            typeof(TransferRequest),
            nameof(TransferRequestItem.TransferRequestId),
            DeleteBehavior.Cascade
        ),
        (typeof(VaultUser), typeof(Vault), nameof(VaultUser.VaultId), DeleteBehavior.Cascade),
    ];

    /// <summary>
    /// Each child listed in <see cref="OwningKeys"/> is held to its parent's tenant by the pair: its key is
    /// <c>(TenantId, ParentId)</c> to the parent's <c>(TenantId, Id)</c>, so the database refuses a child under another
    /// tenant's parent, and it deletes as it did. Every other key is held by
    /// <see cref="Every_key_between_two_tenant_tables_holds_the_tenant"/>.
    /// </summary>
    [Fact]
    public void Each_child_is_held_to_its_parents_tenant_by_the_pair()
    {
        using var db = ModelOnlyContext.Create();

        var wrong = OwningKeys
            .Select(owning =>
            {
                var fk = db
                    .Model.FindEntityType(owning.Child)!
                    .GetForeignKeys()
                    .SingleOrDefault(fk =>
                        fk.PrincipalEntityType.ClrType == owning.Parent && fk.Properties.Any(p => p.Name == owning.Key)
                    );
                string[] pair = [nameof(ITenantEntity.TenantId), owning.Key];
                string[] parentPair = [nameof(ITenantEntity.TenantId), "Id"];
                return fk switch
                {
                    null => $"{owning.Child.Name} has no key to {owning.Parent.Name}",
                    _ when !fk.Properties.Select(p => p.Name).SequenceEqual(pair) =>
                        $"{owning.Child.Name} is held to {owning.Parent.Name} by ({Names(fk.Properties)})",
                    _ when !fk.PrincipalKey.Properties.Select(p => p.Name).SequenceEqual(parentPair) =>
                        $"{owning.Child.Name} is held to {owning.Parent.Name}'s ({Names(fk.PrincipalKey.Properties)})",
                    _ when fk.DeleteBehavior != owning.OnDelete =>
                        $"{owning.Child.Name} → {owning.Parent.Name} deletes {fk.DeleteBehavior}, "
                            + $"not {owning.OnDelete}",
                    _ => null,
                };
            })
            .OfType<string>()
            .ToList();

        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>
    /// An account's <c>TenantId</c> may be empty — a platform account has none — so no pair can name it.
    /// </summary>
    private const string ToAnAccount =
        "an account's TenantId may be empty (a platform account has none), so the pair cannot name it";

    /// <summary>
    /// The keys between two tenant tables that are not the pair, each with why the database holds the row's tenant
    /// without it, or cannot.
    /// </summary>
    private static readonly (Type Child, Type Parent, string Key, string Reason)[] KeysOutsideThePair =
    [
        (
            typeof(InventoryStockParticipant),
            typeof(ApplicationUser),
            nameof(InventoryStockParticipant.UserId),
            ToAnAccount
        ),
        (typeof(Product), typeof(ApplicationUser), nameof(Product.SoldByUserId), ToAnAccount),
        (typeof(TransferRequest), typeof(ApplicationUser), nameof(TransferRequest.CreatedBy), ToAnAccount),
        (typeof(TransferRequest), typeof(ApplicationUser), nameof(TransferRequest.ReviewedByUserId), ToAnAccount),
        (typeof(VaultUser), typeof(ApplicationUser), nameof(VaultUser.UserId), ToAnAccount),
        (
            typeof(VaultMovement),
            typeof(VaultTransaction),
            nameof(VaultMovement.VaultTransactionId),
            "held through VaultId: the key is (VaultTransactionId, VaultId), so the transaction is on the "
                + "movement's own drawer, and the pair holds both the movement and the transaction to that drawer's "
                + "tenant"
        ),
    ];

    /// <summary>
    /// Every key from a tenant's row to another tenant's row is the pair — <c>(TenantId, ParentId)</c> to the parent's
    /// <c>(TenantId, Id)</c> — so the database refuses a row that points at another tenant's, whatever wrote it. Only
    /// the keys written down above are not, each with its reason, and each is still there.
    /// </summary>
    /// <remarks>
    /// Derived from the model, not listed: a key added tomorrow is held to the rule without anyone remembering to. A
    /// pair key never sets its columns null on delete, because SQL Server would null the row's tenant with its parent.
    /// </remarks>
    [Fact]
    public void Every_key_between_two_tenant_tables_holds_the_tenant()
    {
        using var db = ModelOnlyContext.Create();
        var keys = db
            .Model.GetEntityTypes()
            .Where(t => IsTenants(t) && !t.IsOwned())
            .SelectMany(t => t.GetForeignKeys())
            .Where(fk => IsTenants(fk.PrincipalEntityType))
            .ToList();

        var wrong = keys.Where(fk => !KeysOutsideThePair.Any(k => IsKey(fk, k.Child, k.Parent, k.Key)))
            .Select(TenantFault)
            .OfType<string>()
            .Order()
            .ToList();

        Assert.True(wrong.Count == 0, $"{wrong.Count} keys do not hold the tenant: {string.Join("; ", wrong)}");
        // Each one excused is still a key outside the pair: one paired since, or gone, excuses nothing.
        Assert.All(
            KeysOutsideThePair,
            k =>
                Assert.Single(
                    keys,
                    fk => IsKey(fk, k.Child, k.Parent, k.Key) && fk.Properties[0].Name != nameof(ITenantEntity.TenantId)
                )
        );
    }

    private static bool IsKey(IForeignKey fk, Type child, Type parent, string key) =>
        fk.DeclaringEntityType.ClrType == child
        && fk.PrincipalEntityType.ClrType == parent
        && fk.Properties.Any(p => p.Name == key);

    /// <summary>What lets <paramref name="fk"/> point at another tenant's row, or none.</summary>
    private static string? TenantFault(IForeignKey fk)
    {
        var name = $"{fk.DeclaringEntityType.ClrType.Name} → {fk.PrincipalEntityType.ClrType.Name}";
        string[] parentPair = [nameof(ITenantEntity.TenantId), "Id"];
        if (
            fk.Properties.Count != 2
            || fk.Properties[0].Name != nameof(ITenantEntity.TenantId)
            || !fk.PrincipalKey.Properties.Select(p => p.Name).SequenceEqual(parentPair)
        )
            return $"{name} by ({Names(fk.Properties)}) to ({Names(fk.PrincipalKey.Properties)})";
        return fk.DeleteBehavior == DeleteBehavior.SetNull ? $"{name} sets its tenant null with its parent" : null;
    }

    private static string Names(IEnumerable<IReadOnlyProperty> properties) =>
        string.Join(", ", properties.Select(p => p.Name));

    /// <summary>
    /// A photo of another tenant's piece is refused by the database: the photo takes its session's tenant, and no piece
    /// is under that tenant with that id.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_child_of_another_tenants_parent_cannot_be_saved()
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        var other = await TenantSeed.TenantAsync(fixture);
        var theirs = (await TenantSeed.ProductsAsync(fixture, other, 1))[0];
        try
        {
            await using var db = fixture.CreateContext(DataScope.Tenant(tenant));
            db.ProductImages.Add(
                new ProductImage
                {
                    ProductId = theirs,
                    ImageKey = $"tenancy/{Guid.NewGuid():N}.jpg",
                    OriginalFileName = "kolye.jpg",
                }
            );

            var refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            Assert.Equal(547, Assert.IsType<SqlException>(refused.InnerException).Number);
        }
        finally
        {
            await TenantSeed.ClearShelvesAsync(fixture, tenant, other);
        }
    }

    /// <summary>
    /// The platform records a payment for a tenant it names, in a scope with no tenant to stamp: the period it opens
    /// takes the tenant of the subscription it belongs to.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_payment_the_platform_records_opens_a_period_of_its_tenant()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await PlanAsync(db);
        var tenant = await TenantAsync(db);
        db.Subscriptions.Add(Subscription.Create(tenant, plan, BillingCycle.Monthly, new DateOnly(2026, 10, 1), 2));
        await db.SaveChangesAsync();

        var paid = await new RecordPaymentCommandHandler(
            db,
            Options.Create(Terms),
            Notifier(),
            Clock,
            NullLogger<RecordPaymentCommandHandler>.Instance
        ).Handle(
            new RecordPaymentCommand(tenant, PeriodCount: 1, IsSupplementary: false, PaymentMethod.Manual, 900m),
            CancellationToken.None
        );

        Assert.True(paid.IsSuccess, paid.IsFailure ? paid.Error.Code : null);
        Assert.Equal([tenant], await PeriodTenantsAsync(db, tenant));
    }

    /// <summary>The platform opens a trial for a tenant it names: the trial's period is that tenant's.</summary>
    [RequiresDockerFact]
    public async Task A_trial_the_platform_opens_is_a_period_of_its_tenant()
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.SuperAdmin());
        await using var transaction = await db.Database.BeginTransactionAsync();
        var plan = await PlanAsync(db);
        var tenant = await TenantAsync(db);

        var opened = await new CreateSubscriptionCommandHandler(db, Options.Create(Terms), Notifier(), Clock).Handle(
            new CreateSubscriptionCommand(
                tenant,
                plan.Id,
                BillingCycle.Monthly,
                SeatCount: 1,
                ProductLimitOverride: null,
                IsTrial: true
            ),
            CancellationToken.None
        );

        Assert.True(opened.IsSuccess, opened.IsFailure ? opened.Error.Code : null);
        Assert.Equal([tenant], await PeriodTenantsAsync(db, tenant));
    }

    /// <summary>
    /// A jeweler signing up has no tenant yet, and no scope names one: the new tenant's trial period takes it from
    /// the subscription the sign-up opens.
    /// </summary>
    [RequiresDockerFact]
    public async Task A_sign_up_opens_a_trial_period_of_the_new_tenant()
    {
        int plan;
        await using (var db = fixture.CreateContext(DataScope.Platform))
            plan = (await PlanAsync(db)).Id;
        await using var host = new IdentityHost(fixture);
        await using var request = host.Request(DataScope.None);
        var services = request.ServiceProvider;
        var context = services.GetRequiredService<IApplicationDbContext>();
        var provisioning = new TenantProvisioningService(
            services.GetRequiredService<IUserManager>(),
            services.GetRequiredService<IIdentityDirectory>(),
            context,
            new FakeLocalizer(),
            Options.Create(Terms),
            Options.Create(new WelcomeCreditOptions { Enabled = false }),
            Clock
        );

        var signedUp = await provisioning.ProvisionAsync(
            new TenantProvisioning(
                $"Kuyum {Guid.NewGuid():N}"[..20],
                "Vitrin",
                $"{Guid.NewGuid():N}@example.com",
                IdentityHost.Password,
                "Ayşe",
                "Yılmaz",
                DisplayCurrency.TRY,
                BillingCycle.Monthly,
                SeatCount: 1,
                IsTrial: true
            ),
            async ct => Result.Success(await context.SubscriptionPlans.SingleAsync(p => p.Id == plan, ct)),
            CancellationToken.None
        );

        Assert.True(signedUp.IsSuccess, signedUp.IsFailure ? signedUp.Error.Code : null);
        await using var read = fixture.CreateContext(DataScope.Platform);
        Assert.Equal([signedUp.Value.TenantId], await PeriodTenantsAsync(read, signedUp.Value.TenantId));
    }

    /// <summary>
    /// Every table a tenant's row reaches by a foreign key that cannot be empty, and every table reached the same way
    /// from those: the tenant entities, the accounts, and whatever hangs off either.
    /// </summary>
    private static HashSet<IEntityType> TablesHoldingTenantRows(IModel model)
    {
        var holding = model.GetEntityTypes().Where(IsTenants).ToHashSet();
        bool grew;
        do
        {
            grew = false;
            foreach (var type in model.GetEntityTypes().Where(t => !holding.Contains(t)))
                if (
                    type.GetForeignKeys()
                        .Any(fk => holding.Contains(fk.PrincipalEntityType) && fk.Properties.All(p => !p.IsNullable))
                )
                    grew |= holding.Add(type);
        } while (grew);

        return holding;
    }

    private static void AssertNone(string what, IEnumerable<IEntityType> types)
    {
        var tables = types.Select(t => t.GetTableName()).Order().ToList();
        Assert.True(tables.Count == 0, $"{tables.Count} tables {what}: {string.Join(", ", tables)}");
    }

    private static bool IsTenants(IEntityType type) =>
        typeof(ITenantEntity).IsAssignableFrom(type.ClrType)
        || typeof(IMayBelongToTenant).IsAssignableFrom(type.ClrType);

    /// <summary>The tenant each of a tenant's periods is stored under, read from the column itself.</summary>
    private static Task<List<int>> PeriodTenantsAsync(ApplicationDbContext db, int tenant) =>
        db
            .Database.SqlQuery<int>(
                $"""
                SELECT p.TenantId AS Value
                FROM SubscriptionPeriods p
                JOIN Subscriptions s ON s.Id = p.SubscriptionId
                WHERE s.TenantId = {tenant}
                """
            )
            .ToListAsync();

    private static async Task<SubscriptionPlan> PlanAsync(ApplicationDbContext db)
    {
        var plan = SubscriptionPlan.Create($"Plan {Guid.NewGuid():N}", TenantModules.Core, null);
        db.SubscriptionPlans.Add(plan);
        await db.SaveChangesAsync();
        return plan;
    }

    private static async Task<int> TenantAsync(ApplicationDbContext db)
    {
        var tenant = new Tenant { Name = $"Kuyum {Guid.NewGuid():N}"[..20] };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private static SubscriptionStatusChangeNotifier Notifier() =>
        new(new NoPublisher(), NullLogger<SubscriptionStatusChangeNotifier>.Instance);

    private sealed class NoPublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }
}
