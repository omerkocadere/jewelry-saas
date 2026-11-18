namespace KuyumSmart.Domain.Products;

public class ProductCodeCounter : ITenantEntity
{
    public int TenantId { get; set; }
    public int CategoryId { get; set; }
    public int LastSequence { get; set; }
}
