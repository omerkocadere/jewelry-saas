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

    /// <summary>
    /// A drawer in this store still holds something.
    /// </summary>
    /// <remarks>
    /// Deleting the store would take its drawers with it, and a drawer is only removed empty: money
    /// or metal left in one would survive in the totals with nowhere to stand. The shop empties them
    /// first — a drawer other than the kasa can also be moved to another store, contents and all.
    /// </remarks>
    public static readonly Error VaultsNotEmpty = Error.Conflict(
        "Store.Delete.VaultsNotEmpty",
        "A drawer in this store still holds money or metal. Empty its drawers before deleting the store."
    );

    public static readonly Error SuperAdminForbidden = Error.Forbidden(
        "Store.Auth.SuperAdminForbidden",
        "SuperAdmin cannot manage stores. Only store managers can add, update, or delete their own stores."
    );
}
