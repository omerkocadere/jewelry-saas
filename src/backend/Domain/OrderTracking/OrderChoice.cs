namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// One entry of a list the tenant keeps and an order is picked from — a cancel reason, a payment note. The order holds
/// the entry's id, not its words: renaming it renames it on every order, and one an order holds is retired with
/// <see cref="IsActive"/>, never deleted, so old orders still read.
/// </summary>
public abstract class OrderChoice : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>The longest an entry's words are — one line a tenant picks from.</summary>
    public const int NameMaxLength = OrderTrackingSettings.ChoiceMaxLength;

    public int TenantId { get; set; }

    /// <summary>What the tenant calls it; unique among the tenant's entries of the same list, retired ones included.</summary>
    public string Name { get; protected set; } = string.Empty;

    /// <summary>Offered to pick. Off, the entry stays on the orders that hold it and is found by the list's filters.</summary>
    public bool IsActive { get; protected set; } = true;

    public void Update(string name, bool isActive)
    {
        Name = name.Trim();
        IsActive = isActive;
    }
}

/// <summary>Why a cancelled order was cancelled, as the tenant words it: "Müşteri vazgeçti".</summary>
public sealed class OrderCancelReason : OrderChoice
{
    /// <summary>What a tenant starts with: a cancel needs a reason from the list, so the list is never empty.</summary>
    public static readonly IReadOnlyList<string> Defaults =
    [
        "Müşteri vazgeçti",
        "Ödeme gelmedi",
        "Stokta yok",
        "Mükerrer sipariş",
    ];

    private OrderCancelReason() { }

    public static OrderCancelReason Create(string name, bool isActive = true) =>
        new() { Name = name.Trim(), IsActive = isActive };
}

/// <summary>How an order's payment may still change, as the tenant words it: "Görselden sonra havale bekleniyor".</summary>
public sealed class OrderPaymentNote : OrderChoice
{
    private OrderPaymentNote() { }

    public static OrderPaymentNote Create(string name, bool isActive = true) =>
        new() { Name = name.Trim(), IsActive = isActive };
}
