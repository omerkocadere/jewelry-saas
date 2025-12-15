using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Domain.Tenants;

/// <summary>
/// Represents a tenant (organization/company) in the multi-tenant SaaS system.
/// Each tenant has isolated data including users, stores, and products.
/// </summary>
public class Tenant : FullAuditableEntity<int>
{
    /// <summary>
    /// Display name of the tenant/organization.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Whether the tenant is currently active.
    /// Inactive tenants cannot access the system.
    /// </summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Optional description or notes about the tenant.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Contact email for the tenant organization.
    /// </summary>
    public string? ContactEmail { get; set; }

    /// <summary>
    /// Contact phone for the tenant organization.
    /// </summary>
    public string? ContactPhone { get; set; }

    /// <summary>
    /// Controls whether products belonging to this tenant can be accessed via public (anonymous) short code URLs.
    /// Acts as a master switch for tenant-wide public product access.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Authorization Logic:</b>
    /// Product is publicly accessible if ALL conditions are true:
    /// <code>
    /// Product.IsPublic == true
    /// AND Product.State == ProductState.Active
    /// AND Tenant.AllowPublicProducts == true  (THIS FIELD)
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Use Cases:</b>
    /// <list type="bullet">
    ///   <item><description><b>true (default):</b> Normal operation, products with IsPublic=true are accessible</description></item>
    ///   <item><description><b>false:</b> Emergency privacy lockdown, disables ALL public access for ALL products</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Emergency Scenarios:</b>
    /// <list type="bullet">
    ///   <item><description>Data breach investigation - temporarily disable public access</description></item>
    ///   <item><description>Inventory audit - prevent external access during stock count</description></item>
    ///   <item><description>Store closure/transition - hide products during business changes</description></item>
    ///   <item><description>Regulatory compliance - disable access pending legal review</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Behavior When Disabled:</b>
    /// Public short code URLs (https://kuyumsmart.com/p/ABC123) return:
    /// - HTTP 403 Forbidden
    /// - Message: \"Public product access is temporarily disabled for this store\"
    /// - Authenticated users (tenant staff) can still access products via admin panel
    /// </para>
    ///
    /// <b>Default Value:</b> true (new tenants have public access enabled by default)
    ///
    /// <b>Admin Interface:</b>
    /// Displayed as toggle switch in Tenant Settings page:
    /// \"Enable Public Product Access\" - ON/OFF
    /// Warning message when disabling: \"This will make all products private, even those with QR codes printed\"
    /// </remarks>
    public bool AllowPublicProducts { get; set; } = true;

    /// <summary>
    /// S3 object key for tenant's logo image used on thermal labels and invoices.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Purpose:</b>
    /// Logo appears on:
    /// <list type=\"bullet\">\n    ///   <item><description>50x30mm thermal labels (10x10mm, top-right corner)</description></item>
    ///   <item><description>PDF invoices (header, 50x50mm)</description></item>
    ///   <item><description>Public product pages (header, responsive)</description></item>
    ///   <item><description>Email notifications (120x40mm)</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>S3 Key Format:</b>
    /// <code>
    /// LogoImageKey: \"5/logos/logo\"
    ///
    /// Actual S3 objects:
    /// 5/logos/logo_original.png    (Uploaded file, PNG with transparency)
    /// 5/logos/logo_small.png       (50x50px for labels)
    /// 5/logos/logo_medium.png      (120x40px for emails)
    ///
    /// CloudFront URL:
    /// https://d1234567890.cloudfront.net/5/logos/logo_small.png
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Image Requirements:</b>
    /// <list type=\"bullet\">\n    ///   <item><description>Format: PNG (for transparency) or JPEG</description></item>
    ///   <item><description>Recommended: Square aspect ratio (1:1) or wide (3:1)</description></item>
    ///   <item><description>Max Size: 1MB upload</description></item>
    ///   <item><description>Min Resolution: 200x200px (for print quality)</description></item>
    ///   <item><description>Background: Transparent PNG preferred for labels</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Label Generation:</b>
    /// When generating thermal labels, logo is:
    /// <list type=\"bullet\">\n    ///   <item><description>Downloaded from S3 once per batch (cached in memory)</description></item>
    ///   <item><description>Resized to 10x10mm maintaining aspect ratio</description></item>
    ///   <item><description>Positioned in top-right corner of 50x30mm label</description></item>
    ///   <item><description>Skipped if LogoImageKey is null (no logo)</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Nullable:</b> true - Logo is optional (many small stores don't have logos)
    ///
    /// <b>Default:</b> null (no logo uploaded)
    ///
    /// <b>Upload via:</b> Tenant Settings page > \"Upload Logo\" FileUpload component
    /// </remarks>
    public string? LogoImageKey { get; set; }

    // ============================================================
    // Navigation Properties
    // ============================================================

    /// <summary>
    /// Users belonging to this tenant.
    /// Note: Configured as IUser in Domain, mapped to ApplicationUser in EF configuration.
    /// Nullable in EF because it may not be loaded (lazy/explicit loading).
    /// </summary>
    public virtual ICollection<IUser> Users { get; set; } = [];

    /// <summary>
    /// Stores belonging to this tenant.
    /// </summary>
    public virtual ICollection<Store> Stores { get; set; } = [];
}
