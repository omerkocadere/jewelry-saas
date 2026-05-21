using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

public sealed record CategoryDto
{
    public CategoryMeasurementType MeasurementType { get; init; }
    public decimal? MeasurementMin { get; init; }
    public decimal? MeasurementMax { get; init; }
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string? Description { get; init; }
    public int DisplayOrder { get; init; }
}
