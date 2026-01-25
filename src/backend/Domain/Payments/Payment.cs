using KuyumSmart.Domain.SubscriptionPeriods;

namespace KuyumSmart.Domain.Payments;

/// <summary>
/// Represents a payment made by a tenant for subscription.
/// Payments can be manual (recorded by SuperAdmin) or automated (future).
/// </summary>
public sealed class Payment : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>
    /// Foreign key to the Tenant who made this payment.
    /// </summary>
    public int TenantId { get; set; }

    /// <summary>
    /// Amount paid (in local currency).
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Date and time when payment was received.
    /// </summary>
    public DateTimeOffset PaidAt { get; set; }

    /// <summary>
    /// Payment method used (Manual, BankTransfer, CreditCard).
    /// </summary>
    public PaymentMethod PaymentMethod { get; set; }

    /// <summary>
    /// Transaction reference (e.g., bank dekont number, gateway transaction ID).
    /// </summary>
    public string? TransactionReference { get; set; }

    /// <summary>
    /// URL to invoice PDF (if generated).
    /// </summary>
    public string? InvoiceUrl { get; set; }

    /// <summary>
    /// Additional notes about this payment.
    /// </summary>
    public string? Notes { get; set; }

    // Navigation properties

    /// <summary>
    /// The single subscription period this payment covers.
    /// One payment always covers exactly one period (1-to-1).
    /// For multi-month payments (3-month, yearly), the period duration extends accordingly (PeriodCount).
    /// </summary>
    public SubscriptionPeriod? Period { get; set; }
}
