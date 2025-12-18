namespace KuyumSmart.Application.Products.Common;

public sealed record CategoryDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string? Description { get; init; }
    public decimal DefaultProfitMargin { get; init; }
    public int DisplayOrder { get; init; }
}
