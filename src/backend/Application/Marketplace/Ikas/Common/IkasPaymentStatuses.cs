namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>ikas's <c>OrderPaymentStatusEnum</c> — the values this side reads.</summary>
public static class IkasPaymentStatuses
{
    /// <summary>The payment taken.</summary>
    public const string Paid = "PAID";

    /// <summary>More taken than the order now comes to — where ikas leaves an order it refunded in part.</summary>
    public const string OverPaid = "OVER_PAID";

    /// <summary>
    /// Less taken than the order comes to — where ikas leaves a paid order a line of which it cancelled, its total
    /// unchanged.
    /// </summary>
    public const string PartiallyPaid = "PARTIALLY_PAID";

    /// <summary>The payment given back.</summary>
    public const string Refunded = "REFUNDED";
}
