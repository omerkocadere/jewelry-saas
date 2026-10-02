namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>ikas's <c>OrderPaymentStatusEnum</c> — the values this side reads.</summary>
public static class IkasPaymentStatuses
{
    /// <summary>The payment taken.</summary>
    public const string Paid = "PAID";

    /// <summary>The payment given back.</summary>
    public const string Refunded = "REFUNDED";
}
