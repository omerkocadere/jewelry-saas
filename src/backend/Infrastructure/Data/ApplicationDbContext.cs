using System.Linq.Expressions;
using System.Reflection;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Payments;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.SubscriptionPeriods;
using KuyumSmart.Domain.Subscriptions;
using KuyumSmart.Domain.TenantCategorySettings;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace KuyumSmart.Infrastructure.Data;

/// <summary>
/// The application's primary Entity Framework Core context, inheriting from <see cref="IdentityDbContext{TUser, TRole, TKey}"/>
/// to provide ASP.NET Core Identity integration.
/// <para>
/// <b>Identity Integration:</b> This context uses <see cref="ApplicationUser"/> and <see cref="IdentityRole{TKey}"/> with <c>int</c> as the primary key type.
/// The choice of <c>int</c> (rather than the default <c>string</c>) for user and role keys is intentional for consistency with other entities,
/// improved performance, and easier migration from legacy systems that use integer keys.
/// </para>
/// <para>
/// <b>Multi-Tenancy:</b> This context uses global query filters to isolate tenant data. The <see cref="ICurrentUser"/> provides the current
/// tenant context from JWT claims or SuperAdmin impersonation. When TenantId is null (SuperAdmin bypass mode), tenant filters are disabled.
/// </para>
/// <para>
/// <b>Architectural Note:</b> Inheriting from <see cref="IdentityDbContext"/> is a significant architectural decision that tightly couples
/// the application's data model to ASP.NET Core Identity. All migrations and schema changes will include Identity tables.
/// </para>
/// </summary>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ICurrentUser currentUser)
    : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>(options),
        IApplicationDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantSettings> TenantSettings => Set<TenantSettings>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<TenantCategorySetting> TenantCategorySettings => Set<TenantCategorySetting>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductCodeCounter> ProductCodeCounters => Set<ProductCodeCounter>();
    public DbSet<OrphanedS3Image> OrphanedS3Images => Set<OrphanedS3Image>();
    public DbSet<InventoryStock> InventoryStocks => Set<InventoryStock>();
    public DbSet<InventoryStockDetail> InventoryStockDetails => Set<InventoryStockDetail>();
    public DbSet<InventoryStockProductSnapshot> InventoryStockProductSnapshots => Set<InventoryStockProductSnapshot>();

    // Subscription entities
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionPeriod> SubscriptionPeriods => Set<SubscriptionPeriod>();
    public DbSet<Payment> Payments => Set<Payment>();

    /// <summary>
    /// Access to Identity Users as IQueryable<IUser>.
    /// </summary>
    IQueryable<IUser> IApplicationDbContext.Users => Set<ApplicationUser>();

    /// <summary>
    /// Current tenant ID from the current user.
    /// Used in query filters - null means SuperAdmin bypass mode (no filtering).
    /// </summary>
    private int? CurrentTenantId => currentUser?.TenantId;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Apply all configurations from current assembly
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Configure performance indexes (IsDeleted, TenantId)
        ConfigureEntityIndexes(builder);

        // Configure global query filters (soft-delete + multi-tenancy)
        ConfigureGlobalQueryFilters(builder);
    }

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        return Database.BeginTransactionAsync(cancellationToken);
    }

    /// <summary>
    /// Atomically increments <c>SessionVersion</c> for the given user and returns the new value
    /// in a single round-trip, closing the race window where two concurrent logins could both
    /// read the same post-increment value and share a cookie version.
    /// <para>
    /// Uses provider-specific returning syntax:
    /// SQL Server → <c>OUTPUT INSERTED.SessionVersion</c> |
    /// PostgreSQL → <c>RETURNING "SessionVersion"</c>
    /// </para>
    /// <para>
    /// <b>PostgreSQL note:</b> If column casing differs from <c>"SessionVersion"</c> after migration
    /// (e.g. snake_case conventions), update the column name in the Npgsql branch below.
    /// </para>
    /// </summary>
    public async Task<long> IncrementSessionVersionAsync(int userId, CancellationToken cancellationToken = default)
    {
        var provider = Database.ProviderName;

        if (provider?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true)
        {
            var result = await Database
                .SqlQuery<long>(
                    $"UPDATE AspNetUsers SET SessionVersion = SessionVersion + 1 OUTPUT INSERTED.SessionVersion WHERE Id = {userId}"
                )
                .ToListAsync(cancellationToken);

            if (result.Count == 0)
                throw new InvalidOperationException(
                    $"SessionVersion increment matched no row for userId={userId}. The user may have been deleted concurrently."
                );

            return result[0];
        }

        if (provider?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
        {
            // PostgreSQL uses RETURNING instead of OUTPUT INSERTED.
            // Column names below use PascalCase (EF default). If UseSnakeCaseNamingConvention()
            // is applied during migration, change to lower-case snake_case names here.
            var result = await Database
                .SqlQuery<long>(
                    $"UPDATE \"AspNetUsers\" SET \"SessionVersion\" = \"SessionVersion\" + 1 WHERE \"Id\" = {userId} RETURNING \"SessionVersion\""
                )
                .ToListAsync(cancellationToken);

            if (result.Count == 0)
                throw new InvalidOperationException(
                    $"SessionVersion increment matched no row for userId={userId}. The user may have been deleted concurrently."
                );

            return result[0];
        }

        throw new NotSupportedException(
            $"Database provider '{provider}' does not support atomic SessionVersion increment. "
                + "Add the appropriate returning-syntax branch in ApplicationDbContext.IncrementSessionVersionAsync."
        );
    }

    private static void ConfigureEntityIndexes(ModelBuilder modelBuilder)
    {
        foreach (var clrType in modelBuilder.Model.GetEntityTypes().Select(entityType => entityType.ClrType))
        {
            // Add index on IsDeleted for soft-deletable entities
            if (typeof(ISoftDeletable).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasIndex(nameof(ISoftDeletable.IsDeleted));
            }

            // Add index on TenantId for required tenant entities
            if (typeof(ITenantEntity).IsAssignableFrom(clrType))
            {
                modelBuilder.Entity(clrType).HasIndex(nameof(ITenantEntity.TenantId));
            }

            // Add index on TenantId for optional tenant entities (nullable TenantId)
            if (
                typeof(IMayBelongToTenant).IsAssignableFrom(clrType) && !typeof(ITenantEntity).IsAssignableFrom(clrType)
            )
            {
                modelBuilder.Entity(clrType).HasIndex(nameof(IMayBelongToTenant.TenantId));
            }
        }
    }

    /// <summary>
    /// Configures named query filters for soft-delete and multi-tenancy.
    /// Creates separate filters: "SoftDelete" and "TenantFilter" for selective disabling.
    /// Dynamically applies filters to all entities implementing the appropriate interfaces:
    /// - ISoftDeletable: !IsDeleted filter
    /// - ITenantEntity: Required tenant filter (int TenantId)
    /// - IMayBelongToTenant: Optional tenant filter (int? TenantId)
    /// </summary>
    private void ConfigureGlobalQueryFilters(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;

            // Skip if already has a query filter configured elsewhere
            if (entityType.GetDeclaredQueryFilters().Count != 0)
                continue;

            BuildQueryFilters(modelBuilder, clrType);
        }
    }

    /// <summary>
    /// Builds named query filters for the given entity type based on implemented interfaces.
    /// <para>
    /// EF Core 10+ feature: Named filters allow selective disabling (e.g., bypass tenant filter while keeping soft-delete active).
    /// </para>
    /// <para>
    /// Creates two independent filters:
    /// - "SoftDelete": Applied to ISoftDeletable entities (!e.IsDeleted)
    /// - "TenantFilter": Applied to ITenantEntity (required int TenantId) or IMayBelongToTenant (nullable int? TenantId)
    /// </para>
    /// </summary>
    private void BuildQueryFilters(ModelBuilder modelBuilder, Type entityType)
    {
        var isSoftDeletable = typeof(ISoftDeletable).IsAssignableFrom(entityType);
        var isTenantEntity = typeof(ITenantEntity).IsAssignableFrom(entityType);
        var isMayBelongToTenant = typeof(IMayBelongToTenant).IsAssignableFrom(entityType) && !isTenantEntity;

        if (!isSoftDeletable && !isTenantEntity && !isMayBelongToTenant)
            return;

        var parameter = Expression.Parameter(entityType, "e");
        var entityBuilder = modelBuilder.Entity(entityType);

        // Filter 1: Soft-delete (!e.IsDeleted)
        if (isSoftDeletable)
        {
            var isDeletedProperty = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
            var notDeleted = Expression.Not(isDeletedProperty);
            var softDeleteLambda = Expression.Lambda(notDeleted, parameter);

            entityBuilder.HasQueryFilter("SoftDelete", softDeleteLambda);
        }

        // Filter 2: Multi-tenancy (e.TenantId == CurrentTenantId OR SuperAdmin bypass)
        if (isTenantEntity || isMayBelongToTenant)
        {
            // CurrentTenantId from closure (null = SuperAdmin bypass mode)
            var currentTenantIdExpr = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            var superAdminBypass = Expression.Equal(currentTenantIdExpr, Expression.Constant(null, typeof(int?)));

            Expression tenantIdMatch;

            if (isTenantEntity)
            {
                // Required TenantId (int): Strict isolation - only owner tenant or SuperAdmin
                // Filter: CurrentTenantId == null || e.TenantId == CurrentTenantId
                var tenantIdProperty = Expression.Property(parameter, nameof(ITenantEntity.TenantId));
                tenantIdMatch = Expression.Equal(
                    Expression.Convert(tenantIdProperty, typeof(int?)),
                    currentTenantIdExpr
                );
            }
            else // isMayBelongToTenant
            {
                // Nullable TenantId (int?): Same isolation logic as ITenantEntity
                // Filter: CurrentTenantId == null || e.TenantId == CurrentTenantId
                // - e.TenantId == null (SuperAdmin-only data): Only SuperAdmin can access
                // - e.TenantId == X (tenant-specific): Only tenant X or SuperAdmin can access
                var tenantIdProperty = Expression.Property(parameter, nameof(IMayBelongToTenant.TenantId));
                tenantIdMatch = Expression.Equal(tenantIdProperty, currentTenantIdExpr);
            }

            // Final filter: (CurrentTenantId == null) OR (e.TenantId == CurrentTenantId)
            var tenantFilter = Expression.OrElse(superAdminBypass, tenantIdMatch);
            var tenantLambda = Expression.Lambda(tenantFilter, parameter);

            entityBuilder.HasQueryFilter("TenantFilter", tenantLambda);
        }
    }
}
