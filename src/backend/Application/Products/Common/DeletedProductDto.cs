namespace KuyumSmart.Application.Products.Common;

public class DeletedProductDto
{
    public int Id { get; set; }
    public int RemainingDays { get; set; }
    public bool CanRestore { get; set; }
    public string Code { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string? MainImageUrl { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public DateTimeOffset TrashedAt { get; set; }
}
