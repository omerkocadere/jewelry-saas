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
    /// The customer would pass the risk limit the shop set for them. A warning the counter can
    /// override with the right role — not a hard stop, because the jeweler standing there knows
    /// things the limit does not.
    /// </summary>
    public static Error CreditLimitExceeded(decimal limit) =>
        Error.Conflict("CurrentAccount.CreditLimitExceeded", "This sale would put the customer past their {0} limit.", limit);

    /// <summary>
    /// Raised when DbUpdateConcurrencyException is caught — two sellers posted to the same customer
    /// at once and the second lost the race. Retry, do not merge: the balance the caller read is stale.
    /// </summary>
    public static readonly Error BalanceChanged = Error.Conflict(
        "CurrentAccount.Conflict.BalanceChanged",
        "The balance was changed by another operation. Please reload and try again."
    );

    /// <summary>A collection or payment has to say which drawer the money physically moved through.</summary>
    public static readonly Error VaultRequired = Error.Validation(
        "CurrentAccount.VaultRequired",
        "A collection or payment must name the vault it moved through."
    );
}
