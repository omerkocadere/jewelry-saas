namespace KuyumSmart.Application.Stores.Common;

public sealed record StoreDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsActive { get; init; }
}
