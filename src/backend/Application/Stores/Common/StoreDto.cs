namespace KuyumSmart.Application.Stores.Common;

/// <summary>
/// Summary DTO for store entity - used in list views.
/// </summary>
public sealed record StoreDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int TenantId { get; init; }
}
