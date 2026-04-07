namespace KuyumSmart.Domain.Stores;

/// <summary>
/// Domain errors for Store entity operations.
/// All error codes follow the pattern: Store.{Descriptor} or Store.{Feature}.{Descriptor}
/// where Feature is only added when the same descriptor must be disambiguated across operations.
/// </summary>
public static class StoreErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("Store.Get.NotFound", "Store with ID {0} was not found.", id);

    public static Error NameAlreadyExists(string name) =>
        Error.Conflict("Store.NameAlreadyExists", "A store with the name '{0}' already exists.", name);

    public static readonly Error HasProducts = Error.Conflict(
        "Store.Delete.HasProducts",
        "This store has associated products. Delete or move all products before deleting the store."
    );

    public static readonly Error SuperAdminForbidden = Error.Forbidden(
        "Store.Auth.SuperAdminForbidden",
        "SuperAdmin cannot manage stores. Only store managers can add, update, or delete their own stores."
    );
}
