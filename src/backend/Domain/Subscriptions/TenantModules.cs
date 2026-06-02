namespace KuyumSmart.Domain.Subscriptions;

/// <summary>
/// Feature modules a tenant may have access to via their subscription plan.
/// Combined as bit flags for compact storage and fast bitwise checks.
/// <c>Core</c> is always included for any active plan.
/// </summary>
[Flags]
public enum TenantModules
{
    /// <summary>No modules enabled — implicit when no active plan.</summary>
    None = 0,

    /// <summary>Core jewelry-store features (products, stores, basic reports). Always included.</summary>
    Core = 1 << 0,

    /// <summary>RFID / inventory scan workflow.</summary>
    Rfid = 1 << 1,

    /// <summary>E-commerce integrations and public storefront.</summary>
    Ecommerce = 1 << 2,

    /// <summary>E-Fatura / E-Arşiv invoicing.</summary>
    EInvoice = 1 << 3,

    /// <summary>Accounting integrations (general ledger, exports).</summary>
    Accounting = 1 << 4,

    /// <summary>AI Studio — AI-generated product visuals. Access gate; generation additionally requires prepaid credits.</summary>
    AiStudio = 1 << 5,
}
