namespace KuyumSmart.Domain.Products;

public static class ProductErrors
{
    public static readonly Error NotFound = Error.NotFound(
        "Product.NotFound",
        "Belirtilen kısa kod ile ürün bulunamadı."
    );
}
