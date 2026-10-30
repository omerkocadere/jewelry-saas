namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// A step a piece goes through before it ships, as the tenant names it: "Hazırlanıyor", the workshop "P18", "Sevke hazır".
/// </summary>
/// <remarks>Never deleted while a line stands on it — retired with <see cref="IsActive"/>, so old orders still read.</remarks>
public sealed class ProductionStage : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 100;

    public int TenantId { get; set; }

    public string Name { get; private set; } = string.Empty;

    public int SortOrder { get; private set; }

    /// <summary>The piece is finished and waits only for the carrier.</summary>
    public bool IsReadyToShip { get; private set; }

    public bool IsActive { get; private set; } = true;

    private ProductionStage() { }

    public static ProductionStage Create(string name, int sortOrder, bool isReadyToShip, bool isActive) =>
        new()
        {
            Name = name.Trim(),
            SortOrder = sortOrder,
            IsReadyToShip = isReadyToShip,
            IsActive = isActive,
        };

    public void Update(string name, int sortOrder, bool isReadyToShip, bool isActive)
    {
        Name = name.Trim();
        SortOrder = sortOrder;
        IsReadyToShip = isReadyToShip;
        IsActive = isActive;
    }
}
