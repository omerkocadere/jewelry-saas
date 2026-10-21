using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.OrderTracking.Sync;

/// <summary>
/// One shop's turn of the web-shop sync: its catalogue when due, then every order changed since the last turn.
/// </summary>
/// <remarks>
/// <para><b>Reads only.</b> Products and orders come from the shop's ikas store; nothing goes back.</para>
/// <para><b>Picks up where it stopped.</b> Orders are read by when ikas last changed them, from a little before the
/// previous turn's start (<see cref="Overlap"/>) — an order changed while the last turn was reading is read again, never
/// missed. The checkpoint moves only when the whole turn is saved.</para>
/// <para><b>Each order once.</b> A web order is matched by ikas's id (unique per shop in the database too): seen before,
/// it takes ikas's changes (<see cref="TrackedOrder.ApplyChannel"/>), keeping everything the shop decided; new, it gets
/// the shop's next number. Orders placed before <see cref="OrderTrackingSettings.ImportFrom"/> stay in ikas.</para>
/// <para><b>Runs with no session</b> — every read names the shop, every new row is stamped with it.</para>
/// <para><b>A shop's own trouble ends its turn, never the job</b>: credentials ikas refuses, ikas not answering. The
/// next turn tries again.</para>
/// </remarks>
public sealed class OrderTrackingSync(
    IApplicationDbContext context,
    IkasCredentialsReader credentialsReader,
    IIkasShopReader ikas,
    ISubscriptionStatusService subscriptions,
    IOrderArrivalBus arrivals,
    TimeProvider timeProvider,
    ILogger<OrderTrackingSync> logger
)
{
    /// <summary>How far before the last turn's start the next one reads again.</summary>
    public static readonly TimeSpan Overlap = TimeSpan.FromMinutes(5);

    /// <summary>The catalogue is read again at most this often by the schedule; the owner's button reads it at once.</summary>
    public static readonly TimeSpan CatalogEvery = TimeSpan.FromHours(12);

    /// <summary>The shops with an ikas store connected — the ones the schedule may have work for.</summary>
    public async Task<IReadOnlyList<int>> ShopsAsync(CancellationToken cancellationToken)
    {
        var connected = await context
            .MarketplaceConnections.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.Channel == MarketplaceChannel.Ikas)
            .Select(c => c.TenantId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var shops = new List<int>();
        foreach (var tenantId in connected)
        {
            if (await MayRunAsync(tenantId, cancellationToken))
                shops.Add(tenantId);
        }

        return shops;
    }

    /// <summary>The shop's turn.</summary>
    /// <param name="refreshCatalog">Read the products now, however recently they were read.</param>
    public async Task RunAsync(int tenantId, bool refreshCatalog, CancellationToken cancellationToken)
    {
        if (!await MayRunAsync(tenantId, cancellationToken))
            return;

        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
        {
            logger.LogWarning("Order tracking sync skipped shop {TenantId}: {Error}", tenantId, credentials.Error.Code);
            return;
        }

        var now = timeProvider.GetUtcNow();
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(context, tenantId, now, cancellationToken);
        var catalogRead = false;

        if (refreshCatalog || settings.CatalogSyncedAt is not { } synced || now - synced >= CatalogEvery)
        {
            if (!await SyncCatalogAsync(tenantId, credentials.Value, settings, cancellationToken))
                return;
            catalogRead = true;
        }

        await SyncOrdersAsync(tenantId, credentials.Value, settings, catalogRead, cancellationToken);
    }

    /// <summary>A plan with the panel, and a subscription that still lets the shop read.</summary>
    private async Task<bool> MayRunAsync(int tenantId, CancellationToken cancellationToken)
    {
        var status = await subscriptions.GetStatusAsync(tenantId, cancellationToken);
        return status.MayRead() && status.EffectiveModules().Contains(TenantModules.OrderTracking);
    }

    private async Task<bool> SyncCatalogAsync(
        int tenantId,
        IkasCredentials credentials,
        OrderTrackingSettings settings,
        CancellationToken cancellationToken
    )
    {
        var merchant = await ikas.GetMerchantIdAsync(credentials, cancellationToken);
        if (merchant.IsFailure)
            return Failed("merchant", tenantId, merchant.Error);

        var read = await ikas.ListProductsAsync(credentials, cancellationToken);
        if (read.IsFailure)
            return Failed("products", tenantId, read.Error);

        var products = await context
            .OrderCatalogProducts.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(p => p.TenantId == tenantId)
            .ToDictionaryAsync(p => p.ExternalProductId, cancellationToken);

        foreach (var product in read.Value)
        {
            if (!products.TryGetValue(product.Id, out var row))
            {
                row = OrderCatalogProduct.FromChannel(product.Id);
                row.TenantId = tenantId;
                context.OrderCatalogProducts.Add(row);
                products[product.Id] = row;
            }

            row.TakeChannel(
                product.Name,
                product.MainImageId,
                product.Price,
                product.PersonalizationPrompt,
                product.IsActive,
                [.. product.Variants.Select(v => new CatalogVariant { Name = v.TypeName, Values = v.Values })]
            );
        }

        var inStore = read.Value.Select(p => p.Id).ToHashSet();
        foreach (var gone in products.Values.Where(p => !inStore.Contains(p.ExternalProductId)))
            gone.Retire();

        // A variant type met for the first time fills no column until the owner files it: nobody guesses for the shop.
        var mapped = await context
            .VariantFieldMappings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(m => m.TenantId == tenantId)
            .Select(m => m.VariantTypeName)
            .ToListAsync(cancellationToken);
        var known = mapped.ToHashSet(StringComparer.Ordinal);
        foreach (
            var type in read.Value.SelectMany(p => p.Variants).Select(v => v.TypeName).Distinct(StringComparer.Ordinal)
        )
        {
            if (known.Contains(type) || type.Length > VariantFieldMapping.NameMaxLength)
                continue;
            var mapping = VariantFieldMapping.Create(type, LineField.Ignored);
            mapping.TenantId = tenantId;
            context.VariantFieldMappings.Add(mapping);
            known.Add(type);
        }

        settings.CatalogSynced(merchant.Value, timeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task SyncOrdersAsync(
        int tenantId,
        IkasCredentials credentials,
        OrderTrackingSettings settings,
        bool catalogRead,
        CancellationToken cancellationToken
    )
    {
        var startedAt = timeProvider.GetUtcNow();
        var checkedUntil = settings.OrdersCheckedUntil;
        var importFrom = settings.ImportFrom;
        var since = (checkedUntil ?? importFrom) - Overlap;

        var read = await ikas.ListOrdersChangedSinceAsync(credentials, since, cancellationToken);
        if (read.IsFailure)
        {
            Failed("orders", tenantId, read.Error);
            return;
        }

        var catalogIds = await CatalogIdsAsync(tenantId, cancellationToken);

        // An order for a product the catalogue has not met yet: the product was added in ikas since the last read.
        if (
            !catalogRead
            && read.Value.SelectMany(o => o.Lines).Any(l => l.ProductId is { } id && !catalogIds.ContainsKey(id))
            && await SyncCatalogAsync(tenantId, credentials, settings, cancellationToken)
        )
            catalogIds = await CatalogIdsAsync(tenantId, cancellationToken);

        var fields = await context
            .VariantFieldMappings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(m => m.TenantId == tenantId)
            .ToDictionaryAsync(m => m.VariantTypeName, m => m.Field, StringComparer.Ordinal, cancellationToken);

        var ids = read.Value.Select(o => o.Id).ToList();
        var existing = await context
            .TrackedOrders.IgnoreQueryFilters([QueryFilters.Tenant])
            .Include(o => o.Lines)
            .Where(o => o.TenantId == tenantId && o.ExternalOrderId != null && ids.Contains(o.ExternalOrderId))
            .ToDictionaryAsync(o => o.ExternalOrderId!, cancellationToken);

        var now = timeProvider.GetUtcNow();
        foreach (var order in read.Value.Where(o => existing.ContainsKey(o.Id)))
            existing[order.Id].ApplyChannel(IkasOrderTranslator.Translate(order, fields, catalogIds), now);

        // New ones numbered in the order they were placed.
        var fresh = read
            .Value.Where(o => !existing.ContainsKey(o.Id) && o.OrderedAt >= settings.ImportFrom)
            .OrderBy(o => o.OrderedAt)
            .ToList();
        var added = new List<TrackedOrder>(fresh.Count);
        if (fresh.Count > 0)
        {
            var number = await TrackedOrderNumbering.ReserveAsync(context, tenantId, fresh.Count, cancellationToken);
            foreach (var order in fresh)
            {
                var row = TrackedOrder.Import(number++, IkasOrderTranslator.Translate(order, fields, catalogIds), now);
                row.TenantId = tenantId;
                context.TrackedOrders.Add(row);
                added.Add(row);
            }
        }

        await context.SaveChangesAsync(cancellationToken);

        // The checkpoint moves only from where this turn found it. An owner who changed a mapping or the import date
        // while it read has asked for everything again (RereadOrders); writing the tracked row would put this turn's
        // start over that request, and the next turn would read from here.
        await context
            .OrderTrackingSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(s => s.TenantId == tenantId && s.OrdersCheckedUntil == checkedUntil && s.ImportFrom == importFrom)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.OrdersCheckedUntil, startedAt), cancellationToken);

        foreach (var order in added)
            arrivals.Publish(tenantId, new OrderArrival(order.Id));

        if (added.Count > 0)
            logger.LogInformation(
                "Order tracking sync: shop {TenantId} took in {Count} web orders",
                tenantId,
                added.Count
            );
    }

    private Task<Dictionary<string, int>> CatalogIdsAsync(int tenantId, CancellationToken cancellationToken) =>
        context
            .OrderCatalogProducts.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(p => p.TenantId == tenantId)
            .ToDictionaryAsync(p => p.ExternalProductId, p => p.Id, cancellationToken);

    private bool Failed(string what, int tenantId, Error error)
    {
        logger.LogWarning(
            "Order tracking sync could not read the {What} of shop {TenantId}: {Error}",
            what,
            tenantId,
            error.Code
        );
        return false;
    }
}
