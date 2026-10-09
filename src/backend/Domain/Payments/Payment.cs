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
    /// What this payment was collected for. Defaults to <see cref="PaymentPurpose.Subscription"/>; a
    /// credit-package purchase sets <see cref="PaymentPurpose.CreditPurchase"/>. The single Payment table
    /// is the money journal — this discriminator says where each tahsilat was applied.
    /// </summary>
    public PaymentPurpose Purpose { get; set; } = PaymentPurpose.Subscription;

    /// <summary>
    /// Amount paid (in USD) — as the platform's admin stated it. 0 when a period was given at no charge.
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
    /// Foreign key to the subscription period this payment belongs to.
    /// Standard and supplementary payments are always linked to a period; the FK is
    /// kept nullable for forward-compatibility with future flows (e.g. unallocated
    /// credits, refunds) that may record a payment before period assignment.
    /// </summary>
    public int? SubscriptionPeriodId { get; set; }

    /// <summary>
    /// The subscription period this payment belongs to (many-to-one).
    /// Multiple payments can be linked to the same period (e.g., primary + supplementary upgrade payment).
    /// </summary>
    public SubscriptionPeriod? Period { get; set; }
}
