namespace KuyumSmart.Domain.Products;

/// <summary>
/// Product lifecycle state. Drives the Draft → Active → Sold/Archived flow.
/// </summary>
public enum ProductState
{
    /// <summary>Being prepared; hidden from customers, not included in inventory.</summary>
    Draft = 0,

    /// <summary>
    /// Ready for sale. QR labels can be printed; price auto-updates with gold exchange rate.
    /// Price = (PureWeight × GoldRate) × (1 + ProfitMargin)
    /// </summary>
    Active = 1,

    /// <summary>Deactivated; visible in historical reports, hidden from active listings.</summary>
    Archived = 2,

    /// <summary>
    /// In trash; IsDeleted=false. Restorable within 30 days,
    /// after which IsDeleted=true and S3 images are deleted.
    /// </summary>
    Deleted = 3,

    /// <summary>Sold; shown with a "Sold" badge in admin panel. Can revert to Active on return/cancellation.</summary>
    Sold = 4,
}
