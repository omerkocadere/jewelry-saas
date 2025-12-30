namespace KuyumSmart.Domain.Products;

/// <summary>
/// Represents the lifecycle state of a product in the jewelry store inventory system.
/// Controls product visibility, editability, and availability for sale.
/// </summary>
/// <remarks>
/// State transitions are typically linear: Draft → Active → Archived
/// However, products can move back to Active from Archived state if needed (reactivation).
///
/// <para>
/// <b>State Transition Rules:</b>
/// <list type="bullet">
///   <item><description>Draft → Active: Product is ready for sale after completing all required fields</description></item>
///   <item><description>Active → Archived: Product is sold, discontinued, or temporarily removed from inventory</description></item>
///   <item><description>Archived → Active: Product is restocked or made available again</description></item>
///   <item><description>Draft can be soft-deleted without moving to Archived</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Business Rules:</b>
/// <list type="bullet">
///   <item><description>Only Active products can be included in public product listings</description></item>
///   <item><description>Draft products are visible only to store owners and managers</description></item>
///   <item><description>Archived products remain in database for historical reporting but hidden from active inventory</description></item>
///   <item><description>Soft-deleted products (IsDeleted=true) are hidden regardless of state</description></item>
/// </list>
/// </para>
/// </remarks>
public enum ProductState
{
    /// <summary>
    /// Product is being prepared and not yet available for sale.
    /// </summary>
    /// <remarks>
    /// <b>Characteristics:</b>
    /// <list type="bullet">
    ///   <item><description>Default state when creating new products</description></item>
    ///   <item><description>Product details may be incomplete (images, pricing, measurements)</description></item>
    ///   <item><description>Not visible in public catalogs or to customers</description></item>
    ///   <item><description>Visible only to store staff in admin panel</description></item>
    ///   <item><description>QR code is generated but not yet printed on labels</description></item>
    ///   <item><description>Cannot be scanned by customers (will show "Product not available" message)</description></item>
    /// </list>
    ///
    /// <b>Use Cases:</b>
    /// <list type="bullet">
    ///   <item><description>Trial tenants generating demo products</description></item>
    ///   <item><description>Staff adding new inventory before photographing</description></item>
    ///   <item><description>Products awaiting quality control or verification</description></item>
    ///   <item><description>Items with pending certification or documentation</description></item>
    /// </list>
    /// </remarks>
    Draft = 0,

    /// <summary>
    /// Product is complete and available for sale to customers.
    /// </summary>
    /// <remarks>
    /// <b>Characteristics:</b>
    /// <list type="bullet">
    ///   <item><description>All required fields are populated (images, price, weight, purity)</description></item>
    ///   <item><description>Visible in public catalog if product.IsPublic AND tenant.AllowPublicProducts are true</description></item>
    ///   <item><description>QR code labels can be printed and attached to physical jewelry</description></item>
    ///   <item><description>Customers can scan QR code to view product details and calculated price</description></item>
    ///   <item><description>Price automatically updated based on live gold exchange rates</description></item>
    ///   <item><description>Available for purchase inquiries and reservation</description></item>
    /// </list>
    ///
    /// <b>Use Cases:</b>
    /// <list type="bullet">
    ///   <item><description>Products displayed in physical store showcases</description></item>
    ///   <item><description>Items with printed QR labels attached to tags</description></item>
    ///   <item><description>Products shared via short URLs on social media or messaging apps</description></item>
    ///   <item><description>Main inventory available for sale</description></item>
    /// </list>
    ///
    /// <b>Automatic Price Calculation:</b>
    /// Price = (PureWeight * CurrentGoldRate) * (1 + ProfitMargin)
    /// Where ProfitMargin resolves from: Product.ProfitMargin → TenantCategorySettings → Category.DefaultProfitMargin
    /// </remarks>
    Active = 1,

    /// <summary>
    /// Product is no longer active but retained for historical records and reporting.
    /// </summary>
    /// <remarks>
    /// <b>Characteristics:</b>
    /// <list type="bullet">
    ///   <item><description>Removed from active inventory listings and public catalogs</description></item>
    ///   <item><description>Not visible in public searches or product listings</description></item>
    ///   <item><description>Retained in database for sales history, inventory reports, and analytics</description></item>
    ///   <item><description>QR code URLs redirect to "Product no longer available" page</description></item>
    ///   <item><description>Can be reactivated by changing state back to Active if restocked</description></item>
    ///   <item><description>Images remain in S3 storage for historical reference</description></item>
    /// </list>
    ///
    /// <b>Use Cases:</b>
    /// <list type="bullet">
    ///   <item><description>Sold products that are now owned by customers</description></item>
    ///   <item><description>Discontinued product models no longer manufactured</description></item>
    ///   <item><description>Seasonal items removed from active catalog</description></item>
    ///   <item><description>Products temporarily out of stock but may return</description></item>
    ///   <item><description>Items sent for repair or refurbishment</description></item>
    /// </list>
    ///
    /// <b>Difference from Soft Delete:</b>
    /// Archived products are intentionally inactive but preserved for business purposes.
    /// Soft-deleted products (IsDeleted=true) indicate data marked for permanent removal.
    /// Archived products can be easily filtered and reported on; soft-deleted products are hidden by global query filters.
    /// </remarks>
    Archived = 2,

    /// <summary>
    /// Product is in trash/recycle bin pending permanent deletion or restoration.
    /// </summary>
    /// <remarks>
    /// <b>Characteristics:</b>
    /// <list type="bullet">
    ///   <item><description>User clicked "Delete" button - moved to trash</description></item>
    ///   <item><description>NOT visible in any listings (hidden from users)</description></item>
    ///   <item><description>IsDeleted is still false (not permanently deleted yet)</description></item>
    ///   <item><description>Can be restored within 30-day retention period</description></item>
    ///   <item><description>Images remain in S3 for potential restoration</description></item>
    ///   <item><description>After 30 days OR user confirmation: IsDeleted=true (soft delete)</description></item>
    ///   <item><description>Once IsDeleted=true: images deleted from S3, hidden by global query filter</description></item>
    /// </list>
    ///
    /// <b>Use Cases:</b>
    /// <list type="bullet">
    ///   <item><description>User accidentally deleted a product</description></item>
    ///   <item><description>Product marked for deletion but recoverable</description></item>
    ///   <item><description>Compliance with 30-day retention policy</description></item>
    ///   <item><description>Audit trail before permanent removal</description></item>
    /// </list>
    ///
    /// <b>Lifecycle:</b>
    /// Delete Button → State=Deleted, IsDeleted=false (trash, 0-30 days) →
    /// User confirms OR 30 days passed → IsDeleted=true, S3 cleanup (permanent soft delete)
    ///
    /// <b>Difference from Archived:</b>
    /// Deleted products are marked for removal and in trash.
    /// Archived products are intentionally inactive for business reasons (sold, out of stock).
    /// Deleted products have 30-day retention; Archived products have no time limit.
    /// </remarks>
    Deleted = 3,
}
