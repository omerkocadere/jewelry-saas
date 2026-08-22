namespace KuyumSmart.Domain.CurrentAccounts;

public static class CurrentAccountErrors
{
    public static Error NotFound(int customerId) =>
        Error.NotFound("CurrentAccount.Get.NotFound", "Customer {0} has no current account.", customerId);

    public static readonly Error Inactive = Error.Conflict(
        "CurrentAccount.Inactive",
        "This current account is closed and takes no new entries."
    );

    /// <summary>
    /// Raised when DbUpdateConcurrencyException is caught — two sellers posted to the same customer
    /// at once and the second lost the race. Retry, do not merge: the balance the caller read is stale.
    /// </summary>
    public static readonly Error BalanceChanged = Error.Conflict(
        "CurrentAccount.Conflict.BalanceChanged",
        "The balance was changed by another operation. Please reload and try again."
    );

    /// <summary>
    /// Only a correction, an opening balance or a counter collection is typed in by hand. A sale or a
    /// purchase is a consequence of a document, and one posted directly would be a debt with nothing
    /// behind it.
    /// </summary>
    public static Error EntryTypeNotPostable(CurrentAccountEntryType entryType) =>
        Error.Validation(
            "CurrentAccount.EntryTypeNotPostable",
            "A {0} entry comes from a document and cannot be posted by hand.",
            entryType
        );
}
