namespace KuyumSmart.Domain.Customers;

public static class CustomerErrors
{
    public static Error NotFound(int id) =>
        Error.NotFound("Customer.Get.NotFound", "Customer with ID {0} was not found.", id);

    /// <summary>
    /// The phone number is how a counter finds a returning customer, so two cards sharing one make
    /// the search useless and split the account history in half.
    /// </summary>
    public static Error PhoneAlreadyExists(string phoneNumber) =>
        Error.Conflict("Customer.PhoneAlreadyExists", "A customer with phone number '{0}' already exists.", phoneNumber);

    /// <summary>
    /// Deleting a customer who still owes money — or is owed it — would erase the debt with no
    /// record. Settle the account first.
    /// </summary>
    public static readonly Error HasOpenBalance = Error.Conflict(
        "Customer.Delete.HasOpenBalance",
        "This customer's current account is not settled. Clear the balance before deleting."
    );

    public static Error TagNotFound(int id) =>
        Error.NotFound("Customer.Tag.NotFound", "Customer tag with ID {0} was not found.", id);

    public static Error TagNameAlreadyExists(string name) =>
        Error.Conflict("Customer.Tag.NameAlreadyExists", "A customer tag named '{0}' already exists.", name);

    public static Error NoteNotFound(int id) =>
        Error.NotFound("Customer.Note.NotFound", "Customer note with ID {0} was not found.", id);

    /// <summary>Corporate cards are what the invoice layer resolves a tax number from.</summary>
    public static readonly Error TaxNumberRequiredForCorporate = Error.Validation(
        "Customer.TaxNumberRequiredForCorporate",
        "A corporate customer needs a tax number."
    );
}
