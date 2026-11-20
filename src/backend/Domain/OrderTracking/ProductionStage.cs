namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// A step a piece goes through before it ships, as the tenant names it: "Hazırlanıyor", the workshop "P18", "Sevke hazır".
/// </summary>
/// <remarks>
/// Deleted at any time: the pieces on it keep its name (<see cref="TrackedOrderLine.RetiredStageName"/>).
/// </remarks>
public sealed class ProductionStage : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 100;

    public int TenantId { get; set; }

    public string Name { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }

    /// <summary>The colour of the stage's tag in the order list — the tenant's to give, and only a colour: nothing reads it.</summary>
    public StageColor Color { get; private set; } = StageColor.Orange;

    private ProductionStage() { }

    public static ProductionStage Create(string name, int sortOrder, StageColor color) =>
        new()
        {
            Name = name.Trim(),
            SortOrder = sortOrder,
            Color = color,
        };

    public void Update(string name, int sortOrder, StageColor color)
    {
        Name = name.Trim();
        SortOrder = sortOrder;
        Color = color;
    }
}
