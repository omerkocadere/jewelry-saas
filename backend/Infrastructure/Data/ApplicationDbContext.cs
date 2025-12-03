using System.Linq.Expressions;
using System.Reflection;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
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
/// <b>Multi-Tenancy:</b> This context uses global query filters to isolate tenant data. The <see cref="ITenantService"/> provides the current
/// tenant context from JWT claims or SuperAdmin impersonation. When TenantId is null (SuperAdmin bypass mode), tenant filters are disabled.
/// </para>
/// <para>
/// <b>Architectural Note:</b> Inheriting from <see cref="IdentityDbContext"/> is a significant architectural decision that tightly couples
/// the application's data model to ASP.NET Core Identity. All migrations and schema changes will include Identity tables.
/// </para>
/// </summary>
public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>, IApplicationDbContext
{
    private readonly ITenantService? _tenantService;

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
        // Constructor for migrations and design-time scenarios
    }

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ITenantService tenantService)
        : base(options)
    {
        _tenantService = tenantService;
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Store> Stores => Set<Store>();

    /// <summary>
    /// Current tenant ID from the tenant service.
    /// Used in query filters - null means SuperAdmin bypass mode (no filtering).
    /// </summary>
    private int? CurrentTenantId => _tenantService?.TenantId;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Apply all configurations from current assembly
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Configure keyless entities for stored procedure results
        ConfigureKeylessEntities(builder);

        // Configure performance indexes (IsDeleted, TenantId)
        ConfigureEntityIndexes(builder);

        // Configure global query filters (soft-delete + multi-tenancy)
        ConfigureGlobalQueryFilters(builder);
    }

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        return Database.BeginTransactionAsync(cancellationToken);
    }

    private static void ConfigureKeylessEntities(ModelBuilder modelBuilder)
    {
        // Automatically register all IStoredProcedureDto implementations as keyless entities
        // (used for stored procedure results - no primary key, not tracked)
        var applicationAssembly = typeof(IApplicationDbContext).Assembly;
        var spDtoTypes = applicationAssembly
            .GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IStoredProcedureDto).IsAssignableFrom(t))
            .ToList();

        foreach (var dtoType in spDtoTypes)
        {
            var entityBuilder = modelBuilder.Entity(dtoType);
            entityBuilder.HasNoKey().ToView(null);

            // Configure decimal properties with standard precision to suppress warnings
            foreach (var property in dtoType.GetProperties())
            {
                if (property.PropertyType == typeof(decimal) || property.PropertyType == typeof(decimal?))
                {
                    entityBuilder.Property(property.Name).HasPrecision(18, 4);
                }
            }
        }
    }

    private static void ConfigureEntityIndexes(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;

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
    /// Configures global query filters for soft-delete and multi-tenancy.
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
            if (entityType.GetDeclaredQueryFilters().Any())
                continue;

            // Build combined filter expression
            var filterExpression = BuildQueryFilter(clrType);
            if (filterExpression != null)
            {
                modelBuilder.Entity(clrType).HasQueryFilter(filterExpression);
            }
        }
    }

    /// <summary>
    /// Builds a query filter expression for the given entity type based on implemented interfaces.
    /// Combines ISoftDeletable (!IsDeleted), ITenantEntity (required TenantId), and IMayBelongToTenant (nullable TenantId) expressions.
    /// </summary>
    private LambdaExpression? BuildQueryFilter(Type entityType)
    {
        var isSoftDeletable = typeof(ISoftDeletable).IsAssignableFrom(entityType);
        var isTenantEntity = typeof(ITenantEntity).IsAssignableFrom(entityType);
        var isMayBelongToTenant = typeof(IMayBelongToTenant).IsAssignableFrom(entityType) && !isTenantEntity;

        if (!isSoftDeletable && !isTenantEntity && !isMayBelongToTenant)
            return null;

        // Parameter: e => ...
        var parameter = Expression.Parameter(entityType, "e");
        Expression? combinedFilter = null;

        // Soft-delete filter: !e.IsDeleted
        if (isSoftDeletable)
        {
            var isDeletedProperty = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
            var notDeleted = Expression.Not(isDeletedProperty);
            combinedFilter = notDeleted;
        }

        // Access CurrentTenantId via closure (this.CurrentTenantId)
        var currentTenantIdExpr = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));

        // SuperAdmin bypass: CurrentTenantId == null
        var superAdminBypass = Expression.Equal(currentTenantIdExpr, Expression.Constant(null, typeof(int?)));

        // Tenant filter for required TenantId (ITenantEntity): CurrentTenantId == null || e.TenantId == CurrentTenantId
        if (isTenantEntity)
        {
            var tenantIdProperty = Expression.Property(parameter, nameof(ITenantEntity.TenantId));

            // e.TenantId == CurrentTenantId (convert int to int? for comparison)
            var tenantIdMatch = Expression.Equal(
                Expression.Convert(tenantIdProperty, typeof(int?)),
                currentTenantIdExpr
            );

            // Combine: (CurrentTenantId == null) || (e.TenantId == CurrentTenantId)
            var tenantFilter = Expression.OrElse(superAdminBypass, tenantIdMatch);

            combinedFilter = combinedFilter == null ? tenantFilter : Expression.AndAlso(combinedFilter, tenantFilter);
        }

        // Tenant filter for nullable TenantId (IMayBelongToTenant): CurrentTenantId == null || e.TenantId == CurrentTenantId
        if (isMayBelongToTenant)
        {
            var tenantIdProperty = Expression.Property(parameter, nameof(IMayBelongToTenant.TenantId));

            // e.TenantId == CurrentTenantId (both are int?, direct comparison)
            var tenantIdMatch = Expression.Equal(tenantIdProperty, currentTenantIdExpr);

            // Combine: (CurrentTenantId == null) || (e.TenantId == CurrentTenantId)
            var tenantFilter = Expression.OrElse(superAdminBypass, tenantIdMatch);

            combinedFilter = combinedFilter == null ? tenantFilter : Expression.AndAlso(combinedFilter, tenantFilter);
        }

        if (combinedFilter == null)
            return null;

        // Create lambda: e => combinedFilter
        return Expression.Lambda(combinedFilter, parameter);
    }
}
