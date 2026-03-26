using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for Tenant entity.
/// Configures database schema, indexes, relationships, and S3-based features.
/// </summary>
/// <remarks>
/// <para>
/// <b>New Fields (S3 Integration):</b>
/// <list type="bullet">
///   <item><description>AllowPublicProducts: Master switch for emergency privacy lockdown</description></item>
///   <item><description>LogoImageKey: S3 path for tenant logo (thermal labels, invoices)</description></item>
///   <item><description>BaseUrl: Custom domain for branded QR code URLs</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Public Access Authorization Logic:</b>
/// For a product to be accessible via public short code URL:
/// <code>
/// bool IsProductPubliclyAccessible(Product product, Tenant tenant)
/// {
///     return tenant.AllowPublicProducts  // Tenant-level master switch
///         &amp;&amp; product.IsPublic            // Product-level flag
///         &amp;&amp; product.State == ProductState.Active;  // Only active products
/// }
/// </code>
/// </para>
///
/// <para>
/// <b>Custom Domain Configuration:</b>
/// BaseUrl enables branded QR code URLs instead of generic kuyumsmart.com:
/// <code>
/// // Without BaseUrl (default):
/// QR URL: https://kuyumsmart.com/p/AB12CD
///
/// // With BaseUrl set:
/// BaseUrl = "https://altinevi.kuyumsmart.com"
/// QR URL: https://altinevi.kuyumsmart.com/p/AB12CD
/// </code>
///
/// Requires:
/// <list type="bullet">
///   <item><description>DNS CNAME record pointing to main domain</description></item>
///   <item><description>SSL certificate (wildcard *.kuyumsmart.com or specific subdomain)</description></item>
///   <item><description>Application routing configuration to resolve tenant from hostname</description></item>
/// </list>
/// </para>
/// </remarks>
public class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        // String properties
        builder.Property(t => t.Name).HasMaxLength(20).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(1000);
        builder.Property(t => t.ContactEmail).HasMaxLength(255);
        builder.Property(t => t.ContactPhone).HasMaxLength(50);

        // NEW: AllowPublicProducts (master switch for public access)
        builder.Property(t => t.AllowPublicProducts).IsRequired().HasDefaultValue(true);

        // NEW: LogoImageKey (S3 path for tenant logo)
        builder.Property(t => t.LogoImageKey).HasMaxLength(500);

        // NEW: PreferredCurrency (None=0, TRY=1, USD=2, EUR=3)
        builder
            .Property(t => t.PreferredCurrency)
            .IsRequired()
            .HasDefaultValue(DisplayCurrency.TRY)
            .HasSentinel(DisplayCurrency.None);

        // Indexes for filtering and search
        builder.HasIndex(t => t.Name).IsUnique(); // UNIQUE: Tenant name must be unique across system
        builder.HasIndex(t => t.ContactEmail);

        // Created index for dashboard queries (monthly registration stats, recent tenants)
        // Supports: WHERE Created >= twelveMonthsAgo, ORDER BY Created DESC
        // NOTE: Single-column indexes support both ASC and DESC scans efficiently (reverse scan)
        builder.HasIndex(t => t.Created);

        // Configure Users relationship (IUser → ApplicationUser)
        builder
            .HasMany(t => t.Users as ICollection<ApplicationUser>)
            .WithOne(u => u.Tenant)
            .HasForeignKey(u => u.TenantId)
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade

        // Configure Stores relationship
        builder
            .HasMany(t => t.Stores)
            .WithOne(s => s.Tenant)
            .HasForeignKey(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict); // Soft delete handles cascade

        // Configure Subscription relationship
        // One tenant has exactly ONE subscription (enforced by unique index on TenantId in SubscriptionConfiguration)
        builder
            .HasOne(t => t.Subscription)
            .WithOne()
            .HasForeignKey<Subscription>(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
