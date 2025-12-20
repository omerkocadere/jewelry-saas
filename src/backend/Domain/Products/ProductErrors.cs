namespace KuyumSmart.Domain.Products;

public static class ProductErrors
{
    public static readonly Error GetByIdNotFound = Error.NotFound("Product.GetById.NotFound", "Ürün bulunamadı.");

    public static readonly Error GetByShortCodeNotFound = Error.NotFound(
        "Product.GetByShortCode.NotFound",
        "Belirtilen kısa kod için ürün bulunamadı."
    );

    public static readonly Error GetByShortCodeDemoNotFound = Error.NotFound(
        "Product.GetByShortCodeDemo.NotFound",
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

    public static Error NotFound(int id) => Error.NotFound("Product.NotFound", $"{id} numaralı ürün bulunamadı.");

    public static Error CreateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Create.CodeAlreadyExists", $"'{code}' kodlu ürün zaten mevcut.");

    public static Error UpdateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Update.CodeAlreadyExists", $"'{code}' kodlu ürün zaten mevcut.");

    public static readonly Error SuperAdminCannotCreateProduct = Error.Forbidden(
        "Product.Create.SuperAdminCannotCreate",
        "SuperAdmin ürün oluşturamaz. Sadece mağaza yöneticileri kendi mağazaları için ürün ekleyebilir."
    );

    public static readonly Error SuperAdminCannotUpdateProduct = Error.Forbidden(
        "Product.Update.SuperAdminCannotUpdate",
        "SuperAdmin ürün güncelleyemez. Sadece mağaza yöneticileri kendi ürünlerini yönetebilir."
    );

    public static readonly Error CategoryNotFound = Error.NotFound(
        "Product.Update.CategoryNotFound",
        "Kategori bulunamadı."
    );

    public static readonly Error CreateCategoryNotFound = Error.NotFound(
        "Product.Create.CategoryNotFound",
        "Kategori bulunamadı."
    );

    public static readonly Error CreateStoreNotFound = Error.NotFound(
        "Product.Create.StoreNotFound",
        "Mağaza bulunamadı."
    );

    public static Error ImageNotFoundInRemaining(int imageId) =>
        Error.Validation(
            "Product.Update.ImageNotFound",
            $"{imageId} numaralı resim kalan resimler arasında bulunamadı."
        );

    public static readonly Error InvalidImageOrderFormat = Error.Validation(
        "Product.Update.InvalidImageOrderFormat",
        "Geçersiz resim sıralama formatı. Format: 'existing:X' veya 'new:X' olmalıdır."
    );
}
