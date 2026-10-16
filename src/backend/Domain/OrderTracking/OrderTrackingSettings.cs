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

    private OrderTrackingSettings() { }

    public static OrderTrackingSettings Start(DateTimeOffset importFrom) => new() { ImportFrom = importFrom };

    public void SetImportFrom(DateTimeOffset importFrom) => ImportFrom = importFrom;

    public void CatalogSynced(string? merchantId, DateTimeOffset at)
    {
        MerchantId = merchantId ?? MerchantId;
        CatalogSyncedAt = at;
    }

    public void OrdersChecked(DateTimeOffset until) => OrdersCheckedUntil = until;

    /// <summary>
    /// The next sync reads every web order since <see cref="ImportFrom"/> again — after a variant mapping changed, so the
    /// orders already here are filed by the new one.
    /// </summary>
    public void RereadOrders() => OrdersCheckedUntil = null;
}
