using System.Linq.Expressions;
using System.Reflection;
using KuyumSmart.Application.Common.Interfaces;
using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;

namespace KuyumSmart.Infrastructure.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options),
        IApplicationDbContext
{
    public DbSet<Product> Products => Set<Product>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Apply all configurations from current assembly
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Configure soft delete features (filters + indexes) in one pass
        ConfigureSoftDeleteFeatures(modelBuilder);
    }

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        return Database.BeginTransactionAsync(cancellationToken);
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
