namespace KuyumSmart.Domain.Payments;

/// <summary>
/// What a <see cref="Payment"/> was collected for. A payment is the single record of money received
/// from a tenant; this discriminator says where that money was applied. Subscription payments create a
/// billing period; credit purchases mint an AI Studio <c>CreditLot</c> (linked via <c>CreditLot.PaymentId</c>).
/// </summary>
public enum PaymentPurpose
{
    /// <summary>Payment for a subscription billing period (renewal, upgrade, supplementary).</summary>
    Subscription = 0,

    /// <summary>Payment for a prepaid AI Studio credit package.</summary>
    CreditPurchase = 1,
}
