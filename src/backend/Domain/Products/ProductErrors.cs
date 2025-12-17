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

    public static Error NotFound(int id) => Error.NotFound("Product.NotFound", $"Product with ID {id} was not found.");

    public static Error CreateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Create.CodeAlreadyExists", $"Product code '{code}' already exists.");

    public static Error UpdateCodeAlreadyExists(string code) =>
        Error.Conflict("Product.Update.CodeAlreadyExists", $"Product code '{code}' already exists.");

    public static readonly Error SuperAdminCannotCreateProduct = Error.Forbidden(
        "Product.Create.SuperAdminCannotCreate",
        "SuperAdmin cannot create products. Only tenant admins can create products for their stores."
    );

    public static readonly Error SuperAdminCannotUpdateProduct = Error.Forbidden(
        "Product.Update.SuperAdminCannotUpdate",
        "SuperAdmin cannot update products. Only tenant admins can manage their products."
    );
}
