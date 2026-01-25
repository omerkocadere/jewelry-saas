namespace KuyumSmart.Domain.Payments;

/// <summary>
/// Payment method used for subscription payments.
/// </summary>
public enum PaymentMethod
{
    /// <summary>
    /// Manual entry by SuperAdmin.
    /// </summary>
    Manual = 0,

    /// <summary>
    /// Bank transfer (EFT/Havale) - requires transaction reference.
    /// </summary>
    BankTransfer = 1,

    /// <summary>
    /// Credit card payment (manual entry or future gateway integration).
    /// </summary>
    CreditCard = 2,
}
