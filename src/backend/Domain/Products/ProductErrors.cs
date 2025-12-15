namespace KuyumSmart.Domain.Products;

public static class ProductErrors
{
    public static readonly Error GetByIdNotFound = Error.NotFound("Product.GetById.NotFound", "Ürün bulunamadı.");

    public static readonly Error GetByShortCodeNotFound = Error.NotFound(
        "Product.GetByShortCode.NotFound",
        "Belirtilen kısa kod için ürün bulunamadı."
    );

    public static readonly Error InvalidShortCode = Error.Validation(
        "Product.GetByShortCode.InvalidShortCode",
        "Geçersiz kısa kod formatı."
    );

    public static readonly Error NotPublic = Error.Forbidden(
        "Product.GetByShortCode.NotPublic",
        "Bu ürün herkese açık değil. Lütfen mağaza sahibiyle iletişime geçin."
    );
}
