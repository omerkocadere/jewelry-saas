using System.Reflection;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.AiStudio.Studio;
using KuyumSmart.Domain.AiStudio.Studio.Directions;
using KuyumSmart.Domain.AiStudio.Studio.Events;
using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using KuyumSmart.Domain.Banking;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Notifications;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.TenantCategorySettings;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Domain.Transfers;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Infrastructure.Data.ModelConfiguration;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace KuyumSmart.Infrastructure.Data;

/// <summary>
/// The application's primary Entity Framework Core context, inheriting from <see cref="IdentityDbContext{TUser, TRole, TKey}"/>
/// to provide ASP.NET Core Identity integration.
/// <para>
/// <b>Identity Integration:</b> This context uses <see cref="ApplicationUser"/> and <see cref="IdentityRole{TKey}"/> with <c>int</c> as the primary key type.
/// The choice of <c>int</c> (rather than the default <c>string</c>) for user and role keys is intentional for consistency with other entities,
/// improved performance, and easier migration from legacy systems that use integer keys.
/// </para>
/// <para>
/// <b>Multi-Tenancy:</b> This context uses global query filters to isolate tenant data. The <see cref="IDataScope"/> of the unit of
/// work it belongs to says whose rows those are: set by the request pipeline from the principal, or by <see cref="IDataScopeRunner"/>
/// for work of its own. A scope that names no tenant reads no tenant's rows; a cross-tenant read says so with <c>AcrossTenants()</c>.
/// </para>
/// <para>
/// <b>Architectural Note:</b> Inheriting from <see cref="IdentityDbContext"/> is a significant architectural decision that tightly couples
/// the application's data model to ASP.NET Core Identity. All migrations and schema changes will include Identity tables.
/// </para>
/// </summary>
public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>, IApplicationDbContext
{
    private readonly IDataScope dataScope;

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, IDataScope dataScope)
        : base(options)
    {
        this.dataScope = dataScope;
        ChangeTracker.Tracked += (_, e) => TakeTheScopesTenant(e.Entry);
        ChangeTracker.StateChanged += (_, e) => TakeTheScopesTenant(e.Entry);
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<TenantCategorySetting> TenantCategorySettings => Set<TenantCategorySetting>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductCodeCounter> ProductCodeCounters => Set<ProductCodeCounter>();
    public DbSet<InventoryStock> InventoryStocks => Set<InventoryStock>();
    public DbSet<InventoryStockDetail> InventoryStockDetails => Set<InventoryStockDetail>();
    public DbSet<InventoryStockProductSnapshot> InventoryStockProductSnapshots => Set<InventoryStockProductSnapshot>();
    public DbSet<InventoryStockParticipant> InventoryStockParticipants => Set<InventoryStockParticipant>();

    public DbSet<Notification> Notifications => Set<Notification>();

    // Subscription entities
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<SubscriptionPeriod> SubscriptionPeriods => Set<SubscriptionPeriod>();
    public DbSet<Payment> Payments => Set<Payment>();

    // Customers and their running accounts (cari)
    public DbSet<Counterparty> Counterparties => Set<Counterparty>();
    public DbSet<FreezeListEntry> FreezeListEntries => Set<FreezeListEntry>();
    public DbSet<FreezeListVersion> FreezeListVersions => Set<FreezeListVersion>();
    public DbSet<FreezeListStatus> FreezeListStatuses => Set<FreezeListStatus>();
    public DbSet<FreezeListScreening> FreezeListScreenings => Set<FreezeListScreening>();
    public DbSet<FreezeListMatch> FreezeListMatches => Set<FreezeListMatch>();
    public DbSet<IdentityVerification> IdentityVerifications => Set<IdentityVerification>();
    public DbSet<CounterpartySpecialDate> CounterpartySpecialDates => Set<CounterpartySpecialDate>();
    public DbSet<CounterpartyMeasurement> CounterpartyMeasurements => Set<CounterpartyMeasurement>();
    public DbSet<CounterpartyNote> CounterpartyNotes => Set<CounterpartyNote>();
    public DbSet<CounterpartyTag> CounterpartyTags => Set<CounterpartyTag>();
    public DbSet<CounterpartyTagLink> CounterpartyTagLinks => Set<CounterpartyTagLink>();
    public DbSet<CurrentAccount> CurrentAccounts => Set<CurrentAccount>();
    public DbSet<CurrentAccountBalance> CurrentAccountBalances => Set<CurrentAccountBalance>();
    public DbSet<CurrentAccountEntry> CurrentAccountEntries => Set<CurrentAccountEntry>();

    // Valuables — the shared vocabulary for unbarcoded valuables (cash, coins, scrap, bullion)
    public DbSet<GoldCoin> GoldCoins => Set<GoldCoin>();
    public DbSet<TenantGoldRate> TenantGoldRates => Set<TenantGoldRate>();
    public DbSet<TenantCoinRate> TenantCoinRates => Set<TenantCoinRate>();
    public DbSet<TenantSilverBarRate> TenantSilverBarRates => Set<TenantSilverBarRate>();
    public DbSet<TenantFineRate> TenantFineRates => Set<TenantFineRate>();
    public DbSet<TenantCurrencyRate> TenantCurrencyRates => Set<TenantCurrencyRate>();
    public DbSet<TenantPureGoldRate> TenantPureGoldRates => Set<TenantPureGoldRate>();
    public DbSet<PriceScreen> PriceScreens => Set<PriceScreen>();

    // Marketplace — a tenant's credentials for its online channels (ikas); the orders themselves are read live
    public DbSet<MarketplaceConnection> MarketplaceConnections => Set<MarketplaceConnection>();

    public DbSet<TrackedOrder> TrackedOrders => Set<TrackedOrder>();
    public DbSet<TrackedOrderLine> TrackedOrderLines => Set<TrackedOrderLine>();
    public DbSet<TrackedOrderLineChoice> TrackedOrderLineChoices => Set<TrackedOrderLineChoice>();
    public DbSet<WhatsAppCustomer> WhatsAppCustomers => Set<WhatsAppCustomer>();
    public DbSet<OrderCatalogProduct> OrderCatalogProducts => Set<OrderCatalogProduct>();
    public DbSet<OrderProductKind> OrderProductKinds => Set<OrderProductKind>();
    public DbSet<OrderProductGroup> OrderProductGroups => Set<OrderProductGroup>();
    public DbSet<VariantFieldMapping> VariantFieldMappings => Set<VariantFieldMapping>();
    public DbSet<ProductionStage> ProductionStages => Set<ProductionStage>();
    public DbSet<OrderCancelReason> OrderCancelReasons => Set<OrderCancelReason>();
    public DbSet<OrderPaymentNote> OrderPaymentNotes => Set<OrderPaymentNote>();
    public DbSet<OrderTrackingSettings> OrderTrackingSettings => Set<OrderTrackingSettings>();
    public DbSet<TrackedOrderCounter> TrackedOrderCounters => Set<TrackedOrderCounter>();
    public DbSet<DhlParcel> DhlParcels => Set<DhlParcel>();
    public DbSet<DhlUpload> DhlUploads => Set<DhlUpload>();

    // Invoicing — how a tenant invoices its sales, and the one record kept of each invoice: an online order's, or a
    // fiş's
    public DbSet<InvoicingSettings> InvoicingSettings => Set<InvoicingSettings>();
    public DbSet<Invoice> Invoices => Set<Invoice>();

    // Vaults (kasa/depo/çekmece) — the drawers those valuables physically sit in
    public DbSet<Vault> Vaults => Set<Vault>();
    public DbSet<VaultUser> VaultUsers => Set<VaultUser>();
    public DbSet<VaultBalance> VaultBalances => Set<VaultBalance>();
    public DbSet<VaultTransaction> VaultTransactions => Set<VaultTransaction>();
    public DbSet<VaultMovement> VaultMovements => Set<VaultMovement>();
    public DbSet<VaultTransfer> VaultTransfers => Set<VaultTransfer>();
    public DbSet<VaultTransferItem> VaultTransferItems => Set<VaultTransferItem>();
    public DbSet<VaultCount> VaultCounts => Set<VaultCount>();
    public DbSet<VaultCountLine> VaultCountLines => Set<VaultCountLine>();

    // Sales (fiş) — the counter document that moves those drawers and that ledger
    public DbSet<SaleDocument> SaleDocuments => Set<SaleDocument>();
    public DbSet<SaleDocumentItem> SaleDocumentItems => Set<SaleDocumentItem>();
    public DbSet<SaleDocumentTender> SaleDocumentTenders => Set<SaleDocumentTender>();
    public DbSet<SaleDocumentCounter> SaleDocumentCounters => Set<SaleDocumentCounter>();

    public DbSet<CardCommissionRate> CardCommissionRates => Set<CardCommissionRate>();

    // Stock purchases (mal alış) — goods taken in by weight from a workshop or a wholesaler
    public DbSet<StockPurchase> StockPurchases => Set<StockPurchase>();
    public DbSet<StockPurchaseLine> StockPurchaseLines => Set<StockPurchaseLine>();

    // Transfer entities
    public DbSet<TransferRequest> TransferRequests => Set<TransferRequest>();
    public DbSet<TransferRequestItem> TransferRequestItems => Set<TransferRequestItem>();

    // AI Studio credit wallet entities
    public DbSet<CreditPackage> CreditPackages => Set<CreditPackage>();
    public DbSet<CreditLot> CreditLots => Set<CreditLot>();
    public DbSet<CreditTransaction> CreditTransactions => Set<CreditTransaction>();

    // AI Studio render pipeline entities
    public DbSet<AiStudioJob> AiStudioJobs => Set<AiStudioJob>();
    public DbSet<AiStudioAsset> AiStudioAssets => Set<AiStudioAsset>();
    public DbSet<AiStudioAssetEvent> AiStudioAssetEvents => Set<AiStudioAssetEvent>();
    public DbSet<CreativeDirection> CreativeDirections => Set<CreativeDirection>();
    public DbSet<AiStudioInspiration> AiStudioInspirations => Set<AiStudioInspiration>();

    public DbSet<AiStudioInspirationFavorite> AiStudioInspirationFavorites => Set<AiStudioInspirationFavorite>();

    /// <summary>
    /// Access to Identity Users as IQueryable<IUser>.
    /// </summary>
    IQueryable<IUser> IApplicationDbContext.Users => Set<ApplicationUser>();

    /// <inheritdoc />
    public DataScope DataScope => dataScope.Current;

    /// <summary>
    /// A tenant's row added without a tenant takes the data scope's the moment it is tracked as added. A row given one
    /// keeps it; a scope that names no tenant — the platform's, or none — gives none, so a platform write of a tenant's
    /// row sets it. The scope is read for every new tenant row, so work nobody scoped adds none (DataScopeHolder).
    /// </summary>
    /// <remarks>
    /// Before anything is saved, not at the save: the save first looks for changes, and copies each new parent's key —
    /// its tenant with it — into the rows that point at it. A saved row's tenant is part of its key to a parent and
    /// cannot change, so a saved order moved to a customer record made in the same save would take tenant 0 and throw.
    /// Such a parent is added (<c>Add</c>): one EF finds only through a saved row's navigation has its key copied
    /// before EF raises any event (TenantStampTests).
    /// </remarks>
    private void TakeTheScopesTenant(EntityEntry entry)
    {
        if (entry is not { State: EntityState.Added, Entity: ITenantEntity row })
            return;

        var scopesTenant = dataScope.Current.TenantId;
        if (row.TenantId == 0 && scopesTenant is { } tenantId)
            entry.Property(nameof(ITenantEntity.TenantId)).CurrentValue = tenantId;
    }

    /// <summary>
    /// The tenant the data scope names. Consumed by the global query filters registered in
    /// <see cref="OnModelCreating"/>. <c>null</c> names no tenant: no tenant's row matches it.
    /// </summary>
    private int? CurrentTenantId => DataScope.TenantId;

    /// <summary>
    /// The house default for money: <c>decimal(18,2)</c>, lira to the kuruş.
    /// </summary>
    /// <remarks>
    /// <para>Declared once rather than per property. It was written out on thirty-one columns, which
    /// made it a rule every new money column had to remember — and the one that forgets does not fail,
    /// it silently takes the provider's default and only differs when a figure needs the precision.</para>
    ///
    /// <para>Only a default: weighed grams stay <c>(9,2)</c> — a jeweler's scale reads two decimals,
    /// never three — computed fine-metal grams take <c>(12,3)</c>, being a product of weight and
    /// fineness rather than something anyone weighed, and rates keep their own wider scales. All
    /// declared at the property, which is now what a non-default precision <i>means</i> when you
    /// read one.</para>
    /// </remarks>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Apply per-entity IEntityTypeConfiguration<T> classes from this assembly.
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // The TenantId index every tenant entity needs and no key or index already gives it.
        builder.ApplyAutomaticIndexes();

        // Add named global query filters (SoftDelete, TenantFilter) for soft-delete + multi-tenancy.
        builder.ApplyGlobalQueryFilters(() => CurrentTenantId);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Two writers opening the same drawer transaction surface as the concurrency conflict every handler
    /// already answers; see <see cref="LostTransactionOpen"/>. Every other failure is untouched.
    /// </remarks>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        // A unit of work that never named whose rows it touches saves nothing, whatever it writes (DataScopeHolder).
        _ = dataScope.Current;
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        catch (DbUpdateException exception) when (LostTransactionOpen.Is(exception))
        {
            throw LostTransactionOpen.AsConflict(exception);
        }
    }

    /// <inheritdoc cref="SaveChanges(bool)" />
    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default
    )
    {
        _ = dataScope.Current;
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException exception) when (LostTransactionOpen.Is(exception))
        {
            throw LostTransactionOpen.AsConflict(exception);
        }
    }

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        return Database.BeginTransactionAsync(cancellationToken);
    }
}
