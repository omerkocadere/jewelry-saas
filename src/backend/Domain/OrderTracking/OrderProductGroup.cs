namespace KuyumSmart.Domain.OrderTracking;

/// <summary>A group within a kind — "Eş Kolye", "Aile Kolye", "Tasma Kolye" under Kolye. The tenant names
/// them.</summary>
public sealed class OrderProductGroup : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 100;

    public int TenantId { get; set; }

    public int KindId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }

    private OrderProductGroup() { }

    public static OrderProductGroup Create(int kindId, string name, int sortOrder) =>
        new()
        {
            KindId = kindId,
            Name = name.Trim(),
            SortOrder = sortOrder,
        };

    public void Rename(int kindId, string name, int sortOrder)
    {
        KindId = kindId;
        Name = name.Trim();
        SortOrder = sortOrder;
    }
}
