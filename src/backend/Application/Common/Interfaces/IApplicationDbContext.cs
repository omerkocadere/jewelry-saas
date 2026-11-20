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
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace KuyumSmart.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Tenant> Tenants { get; }
    DbSet<TenantSettings> TenantSettings { get; }
    DbSet<Product> Products { get; }
    DbSet<Store> Stores { get; }
    DbSet<ExchangeRate> ExchangeRates { get; }
    DbSet<Category> Categories { get; }
    DbSet<TenantCategorySetting> TenantCategorySettings { get; }
    DbSet<ProductImage> ProductImages { get; }
    DbSet<ProductCodeCounter> ProductCodeCounters { get; }
    DbSet<InventoryStock> InventoryStocks { get; }
    DbSet<InventoryStockDetail> InventoryStockDetails { get; }
    DbSet<InventoryStockProductSnapshot> InventoryStockProductSnapshots { get; }
    DbSet<InventoryStockParticipant> InventoryStockParticipants { get; }

    DbSet<Notification> Notifications { get; }

    // Subscription entities
    DbSet<Subscription> Subscriptions { get; }
    DbSet<SubscriptionPlan> SubscriptionPlans { get; }
    DbSet<SubscriptionPeriod> SubscriptionPeriods { get; }
    DbSet<Payment> Payments { get; }

    // Customers and their running accounts (cari)
    DbSet<Counterparty> Counterparties { get; }
    DbSet<FreezeListEntry> FreezeListEntries { get; }
    DbSet<FreezeListVersion> FreezeListVersions { get; }
    DbSet<FreezeListStatus> FreezeListStatuses { get; }
    DbSet<FreezeListScreening> FreezeListScreenings { get; }
    DbSet<FreezeListMatch> FreezeListMatches { get; }
    DbSet<IdentityVerification> IdentityVerifications { get; }
    DbSet<CounterpartySpecialDate> CounterpartySpecialDates { get; }
    DbSet<CounterpartyMeasurement> CounterpartyMeasurements { get; }
    DbSet<CounterpartyNote> CounterpartyNotes { get; }
    DbSet<CounterpartyTag> CounterpartyTags { get; }
    DbSet<CounterpartyTagLink> CounterpartyTagLinks { get; }
    DbSet<CurrentAccount> CurrentAccounts { get; }
    DbSet<CurrentAccountBalance> CurrentAccountBalances { get; }
    DbSet<CurrentAccountEntry> CurrentAccountEntries { get; }

    // Valuables — the shared vocabulary for unbarcoded valuables (cash, coins, scrap, bullion)
    DbSet<GoldCoin> GoldCoins { get; }
    DbSet<TenantGoldRate> TenantGoldRates { get; }
    DbSet<TenantCoinRate> TenantCoinRates { get; }
    DbSet<TenantSilverBarRate> TenantSilverBarRates { get; }
    DbSet<TenantFineRate> TenantFineRates { get; }
    DbSet<TenantCurrencyRate> TenantCurrencyRates { get; }
    DbSet<TenantPureGoldRate> TenantPureGoldRates { get; }

    // Price screens — the TVs a tenant pairs to show its own buy and sell prices
    DbSet<PriceScreen> PriceScreens { get; }

    // Marketplace — a tenant's credentials for its online channels (ikas); the orders themselves are read live
    DbSet<MarketplaceConnection> MarketplaceConnections { get; }

    // The order-tracking panel (Sipariş Takip). An order's lines, calls and timeline are reached through the order; a
    // piece's choices are reached here too, by the owner's mapping change that moves them to another column, and the
    // pieces themselves by the stage delete, which writes a stage's name on them without loading an order.
    DbSet<TrackedOrder> TrackedOrders { get; }
    DbSet<TrackedOrderLine> TrackedOrderLines { get; }
    DbSet<TrackedOrderLineChoice> TrackedOrderLineChoices { get; }
    DbSet<WhatsAppCustomer> WhatsAppCustomers { get; }
    DbSet<OrderCatalogProduct> OrderCatalogProducts { get; }
    DbSet<OrderProductKind> OrderProductKinds { get; }
    DbSet<OrderProductGroup> OrderProductGroups { get; }
    DbSet<VariantFieldMapping> VariantFieldMappings { get; }
    DbSet<ProductionStage> ProductionStages { get; }
    DbSet<OrderCancelReason> OrderCancelReasons { get; }
    DbSet<OrderPaymentNote> OrderPaymentNotes { get; }
    DbSet<OrderTrackingSettings> OrderTrackingSettings { get; }
    DbSet<TrackedOrderCounter> TrackedOrderCounters { get; }

    // DHL's shipment export: the tenant's parcels as DHL last told them, and the uploads that told it.
    DbSet<DhlParcel> DhlParcels { get; }
    DbSet<DhlUpload> DhlUploads { get; }

    // Invoicing — how a tenant invoices its sales, and the one record kept of each invoice: an online order's, or a
    // fiş's
    DbSet<InvoicingSettings> InvoicingSettings { get; }
    DbSet<Invoice> Invoices { get; }

    // Vaults (kasa/depo/çekmece) — the drawers those valuables physically sit in
    DbSet<Vault> Vaults { get; }
    DbSet<VaultUser> VaultUsers { get; }
    DbSet<VaultBalance> VaultBalances { get; }
    DbSet<VaultTransaction> VaultTransactions { get; }
    DbSet<VaultMovement> VaultMovements { get; }
    DbSet<VaultTransfer> VaultTransfers { get; }
    DbSet<VaultTransferItem> VaultTransferItems { get; }
    DbSet<VaultCount> VaultCounts { get; }
    DbSet<VaultCountLine> VaultCountLines { get; }

    // Sales (fiş) — the counter document that moves those drawers and that ledger
    DbSet<SaleDocument> SaleDocuments { get; }
    DbSet<SaleDocumentItem> SaleDocumentItems { get; }
    DbSet<SaleDocumentTender> SaleDocumentTenders { get; }
    DbSet<SaleDocumentCounter> SaleDocumentCounters { get; }

    DbSet<CardCommissionRate> CardCommissionRates { get; }

    // Stock purchases (mal alış) — goods taken in by weight from a workshop or a wholesaler
    DbSet<StockPurchase> StockPurchases { get; }
    DbSet<StockPurchaseLine> StockPurchaseLines { get; }

    // Transfer entities
    DbSet<TransferRequest> TransferRequests { get; }
    DbSet<TransferRequestItem> TransferRequestItems { get; }

    // AI Studio credit wallet entities
    DbSet<CreditPackage> CreditPackages { get; }
    DbSet<CreditLot> CreditLots { get; }
    DbSet<CreditTransaction> CreditTransactions { get; }

    // AI Studio render pipeline entities
    DbSet<AiStudioJob> AiStudioJobs { get; }
    DbSet<AiStudioAsset> AiStudioAssets { get; }
    DbSet<AiStudioAssetEvent> AiStudioAssetEvents { get; }
    DbSet<CreativeDirection> CreativeDirections { get; }

    // Curated inspiration gallery — platform-owned (NOT tenant-scoped); favorites are per tenant.
    DbSet<AiStudioInspiration> AiStudioInspirations { get; }
    DbSet<AiStudioInspirationFavorite> AiStudioInspirationFavorites { get; }

    /// <summary>
    /// Access to Identity Users (returns IUser to avoid tight coupling to Infrastructure).
    /// Cast to ApplicationUser in Infrastructure layer when needed.
    /// </summary>
    IQueryable<IUser> Users { get; }

    /// <summary>Whose rows this context reads and writes: what its global tenant filter compares against.</summary>
    DataScope DataScope { get; }

    /// <summary>
    /// Provides access to database-related information and operations (for execution strategy).
    /// </summary>
    DatabaseFacade Database { get; }

    /// <summary>
    /// Change tracker for the context. Used to call <c>Clear()</c> at the top of an execution-strategy
    /// delegate so each retry attempt starts from clean state (no double-insert on a transient-failure replay).
    /// </summary>
    ChangeTracker ChangeTracker { get; }

    /// <summary>
    /// Gets a DbSet for any entity type (used for keyless entities and stored procedure results).
    /// </summary>
    DbSet<TEntity> Set<TEntity>()
        where TEntity : class;

    /// <summary>
    /// Gets the change-tracker entry for an entity instance.
    /// Used to manually set EntityState (e.g., Detached) when a concurrency conflict
    /// requires rolling back a partially-tracked entity without calling SaveChangesAsync.
    /// </summary>
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}
