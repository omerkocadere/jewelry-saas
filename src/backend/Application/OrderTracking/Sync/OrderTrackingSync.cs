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
/// <para><b>A shop's own trouble ends its turn, never the job.</b> ikas not answering: the next turn tries again. A
/// connection ikas refuses — the app removed from the store, a secret no longer valid — no turn can get past, so it is
/// not asked again until the owner connects the store anew (<see cref="OrderTrackingSettings.ConnectionRefusedAt"/>);
/// asked every turn, it would only feed the error rate at which ikas locks an app out, and the panel says so instead
/// of the web orders quietly stopping.</para>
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

    /// <summary>
    /// The catalogue is read again at most this often by the schedule; the owner's button reads it at the next turn
    /// (<see cref="OrderTrackingSettings.CatalogAsked"/>).
    /// </summary>
    public static readonly TimeSpan CatalogEvery = TimeSpan.FromHours(12);

    /// <summary>
    /// The shops with an ikas store connected and not refused — the ones the schedule may have work for.
    /// </summary>
    public async Task<IReadOnlyList<int>> ShopsAsync(CancellationToken cancellationToken)
    {
        var refused = context
            .OrderTrackingSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(s => s.ConnectionRefusedAt != null)
            .Select(s => s.TenantId);
        var connected = await context
            .MarketplaceConnections.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.Channel == MarketplaceChannel.Ikas && !refused.Contains(c.TenantId))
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
    public async Task RunAsync(int tenantId, CancellationToken cancellationToken)
    {
        if (!await MayRunAsync(tenantId, cancellationToken))
            return;

        var now = timeProvider.GetUtcNow();
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(context, tenantId, now, cancellationToken);
        if (settings.ConnectionRefusedAt is not null)
            return;

        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
        {
            await FailedAsync("credentials", tenantId, settings, credentials.Error, cancellationToken);
            return;
        }

        var catalogRead = false;

        if (settings.CatalogAsked || settings.CatalogSyncedAt is not { } synced || now - synced >= CatalogEvery)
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
            return await FailedAsync("merchant", tenantId, settings, merchant.Error, cancellationToken);

        var read = await ikas.ListProductsAsync(credentials, cancellationToken);
        if (read.IsFailure)
            return await FailedAsync("products", tenantId, settings, read.Error, cancellationToken);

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
        var rereads = settings.RereadRequests;
        var since = (settings.OrdersCheckedUntil ?? settings.ImportFrom) - Overlap;

        var read = await ikas.ListOrdersChangedSinceAsync(credentials, since, cancellationToken);
        if (read.IsFailure)
        {
            await FailedAsync("orders", tenantId, settings, read.Error, cancellationToken);
            return;
        }

        var catalogIds = await CatalogIdsAsync(tenantId, cancellationToken);

        // An order for a product the catalogue has not met yet: the product was added in ikas since the last read. A read
        // that fails ends the turn before the checkpoint moves — taken in now, the piece would keep no link to its product
        // (no kind, no group) until ikas happened to change the order again.
        if (
            !catalogRead
            && read.Value.SelectMany(o => o.Lines).Any(l => l.ProductId is { } id && !catalogIds.ContainsKey(id))
        )
        {
            if (!await SyncCatalogAsync(tenantId, credentials, settings, cancellationToken))
                return;
            catalogIds = await CatalogIdsAsync(tenantId, cancellationToken);
        }

        var fields = await context
            .VariantFieldMappings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(m => m.TenantId == tenantId)
            .ToDictionaryAsync(m => m.VariantTypeName, m => m.Field, StringComparer.Ordinal, cancellationToken);

        var ids = read.Value.Select(o => o.Id).ToList();
        var existing = await context
            .TrackedOrders.IgnoreQueryFilters([QueryFilters.Tenant])
            .Include(o => o.Lines)
            .Where(o => o.TenantId == tenantId && o.ExternalOrderId != null && ids.Contains(o.ExternalOrderId))
            // Every order of ikas's answer at once, tens to hundreds: one query would repeat each order's wide row for
            // every choice of every piece, so the orders, the pieces and the choices are read apart.
            .AsSplitQuery()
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

        // The checkpoint moves only if no re-read was asked for since the settings were read. An owner who changed a
        // mapping or the import date meanwhile has asked for everything again (RereadOrders), and this turn may have
        // filed its orders the old way; writing the tracked row would put this turn's start over that request.
        await context
            .OrderTrackingSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(s => s.TenantId == tenantId && s.RereadRequests == rereads)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.OrdersCheckedUntil, startedAt), cancellationToken);

        foreach (var order in added)
            arrivals.Publish(tenantId, new OrderArrival(order.Id, EnteredBy: null));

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

    /// <summary>The answers that mean the connection itself is gone: only connecting the store again gets past them.</summary>
    private static readonly HashSet<string> Refusals =
    [
        MarketplaceErrors.NotConnected.Code,
        MarketplaceErrors.CredentialsRejected.Code,
        MarketplaceErrors.CredentialsUnreadable.Code,
    ];

    /// <summary>Ends the turn — and the sync for the shop, when ikas refused the connection. Always false.</summary>
    private async Task<bool> FailedAsync(
        string what,
        int tenantId,
        OrderTrackingSettings settings,
        Error error,
        CancellationToken cancellationToken
    )
    {
        if (Refusals.Contains(error.Code))
        {
            settings.ConnectionRefused(timeProvider.GetUtcNow());
            await context.SaveChangesAsync(cancellationToken);
            logger.LogWarning(
                "Order tracking sync stopped for shop {TenantId}: its ikas connection was refused ({Error})",
                tenantId,
                error.Code
            );
            return false;
        }

        logger.LogWarning(
            "Order tracking sync could not read the {What} of shop {TenantId}: {Error}",
            what,
            tenantId,
            error.Code
        );
        return false;
    }
}
