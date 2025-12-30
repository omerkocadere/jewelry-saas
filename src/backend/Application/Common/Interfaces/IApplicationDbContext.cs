using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace KuyumSmart.Application.Common.Interfaces;

/// <summary>
/// Database context interface for application layer (dependency inversion principle).
/// Exposes DbSets for all entities and transaction management methods.
/// </summary>
/// <remarks>
/// <para>
/// <b>Query Filters:</b>
/// ApplicationDbContext applies global query filters automatically:
/// <list type="bullet">
///   <item><description>ISoftDeletable: WHERE IsDeleted = 0 (exclude soft-deleted records)</description></item>
///   <item><description>ITenantEntity: WHERE TenantId = currentTenantId (multi-tenant isolation)</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>New DbSets (S3 Integration):</b>
/// <list type="bullet">
///   <item><description>Categories: Global jewelry categories with default profit margins</description></item>
///   <item><description>TenantCategorySettings: Tenant-specific profit margin overrides</description></item>
///   <item><description>ProductImages: S3-based product image storage with gallery support</description></item>
/// </list>
/// </para>
/// </remarks>
public interface IApplicationDbContext
{
    /// <summary>
    /// Tenants (jewelry stores) in the multi-tenant system.
    /// Query filter: None (tenants are top-level entities).
    /// </summary>
    DbSet<Tenant> Tenants { get; }

    /// <summary>
    /// Products (jewelry items) owned by tenants.
    /// Query filters: Soft delete + Tenant isolation.
    /// </summary>
    DbSet<Product> Products { get; }

    /// <summary>
    /// Physical stores belonging to tenants.
    /// Query filters: Soft delete + Tenant isolation.
    /// </summary>
    DbSet<Store> Stores { get; }

    /// <summary>
    /// Gold exchange rates (TRY per gram) for price calculations.
    /// Query filter: Soft delete only (no tenant isolation - global rates).
    /// </summary>
    DbSet<ExchangeRate> ExchangeRates { get; }

    /// <summary>
    /// Global jewelry categories (e.g., Ring, Necklace, Bracelet) with default profit margins.
    /// Query filter: Soft delete only (no tenant isolation - shared categories).
    /// </summary>
    DbSet<Category> Categories { get; }

    /// <summary>
    /// Tenant-specific profit margin overrides for categories.
    /// Query filters: Soft delete + Tenant isolation.
    /// </summary>
    DbSet<TenantCategorySettings> TenantCategorySettings { get; }

    /// <summary>
    /// Product images stored in S3 with multi-size thumbnail support.
    /// Query filters: Soft delete + Tenant isolation (via Product.TenantId).
    /// </summary>
    DbSet<ProductImage> ProductImages { get; }

    /// <summary>
    /// Orphaned S3 images that failed to delete and need background job retry.
    /// No tenant isolation - these are cleanup records.
    /// </summary>
    DbSet<OrphanedS3Image> OrphanedS3Images { get; }

    /// <summary>
    /// Provides access to database-related information and operations (for execution strategy).
    /// </summary>
    DatabaseFacade Database { get; }

    /// <summary>
    /// Gets a DbSet for any entity type (used for keyless entities and stored procedure results).
    /// </summary>
    DbSet<TEntity> Set<TEntity>()
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}
