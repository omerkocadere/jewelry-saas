using System.Linq.Expressions;
using System.Reflection;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.ExchangeRates;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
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
/// <b>Architectural Note:</b> Inheriting from <see cref="IdentityDbContext"/> is a significant architectural decision that tightly couples
/// the application's data model to ASP.NET Core Identity. All migrations and schema changes will include Identity tables.
/// </para>
/// </summary>
public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>(options),
        IApplicationDbContext
{
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Store> Stores => Set<Store>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Apply all configurations from current assembly
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Configure keyless entities for stored procedure results
        ConfigureKeylessEntities(builder);

        // Configure soft delete features (filters + indexes) in one pass
        ConfigureSoftDeleteFeatures(builder);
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

    private static void ConfigureSoftDeleteFeatures(ModelBuilder modelBuilder)
    {
        // Get all soft-deletable entity types
        var softDeletableEntityTypes = modelBuilder
            .Model.GetEntityTypes()
            .Where(entityType => typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
            .Select(entityType => entityType.ClrType)
            .ToList();

        foreach (var clrType in softDeletableEntityTypes)
        {
            // 1. Apply global query filter: entity => !entity.IsDeleted
            var parameter = Expression.Parameter(clrType, "entity");
            var isDeletedProperty = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
            var notDeleted = Expression.Not(isDeletedProperty);
            var lambda = Expression.Lambda(notDeleted, parameter);
            modelBuilder.Entity(clrType).HasQueryFilter(lambda);

            // 2. Add performance index on IsDeleted column
            modelBuilder.Entity(clrType).HasIndex(nameof(ISoftDeletable.IsDeleted));
        }
    }
}
