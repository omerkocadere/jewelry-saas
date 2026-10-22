namespace KuyumSmart.Domain.OrderTracking;

/// <summary>The shop's order-tracking settings: how far back web orders are taken, and where the sync has read to.</summary>
public sealed class OrderTrackingSettings : BaseAuditableEntity<int>, ITenantEntity
{
    public const int MerchantIdMaxLength = 64;

    public int TenantId { get; set; }

    /// <summary>Web orders placed before this are not brought into the panel — the shop's history stays in the web shop.</summary>
    public DateTimeOffset ImportFrom { get; private set; }

    /// <summary>The web shop's store id — part of every product picture's address.</summary>
    public string? MerchantId { get; private set; }

    /// <summary>Every web order changed before this has been read. Null until the first sync finishes.</summary>
    public DateTimeOffset? OrdersCheckedUntil { get; private set; }

    public DateTimeOffset? CatalogSyncedAt { get; private set; }

    /// <summary>
    /// The owner asked for the products to be read again, however recently they were. Kept here rather than handed to
    /// one job, so a "sync now" that finds a turn running is done by the next one.
    /// </summary>
    public bool CatalogAsked { get; private set; }

    /// <summary>
    /// How many times the owner has asked for every order again (<see cref="RereadOrders"/>). A turn moves
    /// <see cref="OrdersCheckedUntil"/> only when this has not changed while it read: the checkpoint alone cannot say,
    /// since a re-read asked during a turn that began with none writes null over null.
    /// </summary>
    public int RereadRequests { get; private set; }

    /// <summary>
    /// When ikas refused the shop's connection — an app removed from the store, a secret no longer valid. The sync
    /// does not ask again until the owner connects the store again; null while it reads.
    /// </summary>
    public DateTimeOffset? ConnectionRefusedAt { get; private set; }

    private OrderTrackingSettings() { }

    /// <summary>ikas refused the connection: no turn asks it again until it is connected anew. The first refusal's time stays.</summary>
    public void ConnectionRefused(DateTimeOffset at) => ConnectionRefusedAt ??= at;

    /// <summary>The store was connected again: the next turn reads.</summary>
    public void ConnectionRestored() => ConnectionRefusedAt = null;

    public static OrderTrackingSettings Start(DateTimeOffset importFrom) => new() { ImportFrom = importFrom };

    public void SetImportFrom(DateTimeOffset importFrom) => ImportFrom = importFrom;

    public void CatalogSynced(string merchantId, DateTimeOffset at)
    {
        MerchantId = merchantId;
        CatalogSyncedAt = at;
        CatalogAsked = false;
    }

    public void AskForCatalog() => CatalogAsked = true;

    /// <summary>
    /// The next sync reads every web order since <see cref="ImportFrom"/> again — after a variant mapping changed, so the
    /// orders already here are filed by the new one.
    /// </summary>
    public void RereadOrders()
    {
        OrdersCheckedUntil = null;
        RereadRequests++;
    }
}
