namespace KuyumSmart.Domain.Stores;

/// <summary>
/// Domain errors for Store entity operations.
/// All error codes follow the pattern: Store.{Operation}.{ErrorType}
/// </summary>
public static class StoreErrors
{
    public static Error NotFound(int id) => Error.NotFound("Store.NotFound", $"{id} numaralı mağaza bulunamadı.");

    public static readonly Error GetByIdNotFound = Error.NotFound("Store.GetById.NotFound", "Mağaza bulunamadı.");

    public static Error CreateNameAlreadyExists(string name) =>
        Error.Conflict("Store.Create.NameAlreadyExists", $"'{name}' adında bir mağaza zaten mevcut.");

    public static Error UpdateNameAlreadyExists(string name) =>
        Error.Conflict("Store.Update.NameAlreadyExists", $"'{name}' adında bir mağaza zaten mevcut.");

    public static readonly Error HasProducts = Error.Conflict(
        "Store.Delete.HasProducts",
        "Bu mağazaya ait ürünler var. Önce ürünleri silmeniz veya başka bir mağazaya taşımanız gerekiyor."
    );

    public static readonly Error SuperAdminCannotCreateStore = Error.Forbidden(
        "Store.Create.SuperAdminCannotCreate",
        "SuperAdmin mağaza oluşturamaz. Sadece mağaza yöneticileri kendi hesapları için mağaza ekleyebilir."
    );

    public static readonly Error SuperAdminCannotUpdateStore = Error.Forbidden(
        "Store.Update.SuperAdminCannotUpdate",
        "SuperAdmin mağaza güncelleyemez. Sadece mağaza yöneticileri kendi mağazalarını yönetebilir."
    );

    public static readonly Error SuperAdminCannotDeleteStore = Error.Forbidden(
        "Store.Delete.SuperAdminCannotDelete",
        "SuperAdmin mağaza silemez. Sadece mağaza yöneticileri kendi mağazalarını silebilir."
    );
}
