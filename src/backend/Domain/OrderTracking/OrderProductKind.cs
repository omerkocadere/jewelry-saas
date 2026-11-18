namespace KuyumSmart.Domain.OrderTracking;

/// <summary>What kind of piece a product is: Kolye, Bilezik, Bileklik, Yüzük. The tenant names them.</summary>
public sealed class OrderProductKind : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 100;

    public int TenantId { get; set; }

    public string Name { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }

    private OrderProductKind() { }

    public static OrderProductKind Create(string name, int sortOrder) =>
        new() { Name = name.Trim(), SortOrder = sortOrder };

    public void Rename(string name, int sortOrder)
    {
        Name = name.Trim();
        SortOrder = sortOrder;
    }
}
