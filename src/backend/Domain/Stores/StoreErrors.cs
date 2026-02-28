namespace KuyumSmart.Domain.Stores;

/// <summary>
/// Domain errors for Store entity operations.
/// All error codes follow the pattern: Store.{Operation}.{ErrorType}
/// </summary>
public static class StoreErrors
{
    public static Error NotFound(int id) => Error.NotFound("Store.NotFound", "Store with ID {0} was not found.", id);

    public static readonly Error GetByIdNotFound = Error.NotFound("Store.GetById.NotFound", "Store not found.");

    public static Error CreateNameAlreadyExists(string name) =>
        Error.Conflict("Store.Create.NameAlreadyExists", "A store with the name '{0}' already exists.", name);

    public static Error UpdateNameAlreadyExists(string name) =>
        Error.Conflict("Store.Update.NameAlreadyExists", "A store with the name '{0}' already exists.", name);

    public static readonly Error HasProducts = Error.Conflict(
        "Store.Delete.HasProducts",
        "This store has associated products. Delete or move all products before deleting the store."
    );

    public static readonly Error SuperAdminCannotCreateStore = Error.Forbidden(
        "Store.Create.SuperAdminCannotCreate",
        "SuperAdmin cannot create stores. Only store managers can add stores for their own accounts."
    );

    public static readonly Error SuperAdminCannotUpdateStore = Error.Forbidden(
        "Store.Update.SuperAdminCannotUpdate",
        "SuperAdmin cannot update stores. Only store managers can manage their own stores."
    );

    public static readonly Error SuperAdminCannotDeleteStore = Error.Forbidden(
        "Store.Delete.SuperAdminCannotDelete",
        "SuperAdmin cannot delete stores. Only store managers can delete their own stores."
    );
}
