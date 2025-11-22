using System.Linq.Expressions;
using System.Reflection;
using KuyumSmart.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;

namespace KuyumSmart.Infrastructure.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options),
        IApplicationDbContext
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Apply all configurations from current assembly
        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Configure soft delete features (filters + indexes) in one pass
        ConfigureSoftDeleteFeatures(builder);
    }

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        return Database.BeginTransactionAsync(cancellationToken);
    }

    private static void ConfigureSoftDeleteFeatures(ModelBuilder modelBuilder)
    {
        // Get all soft-deletable entities once
        var softDeletableEntityTypes = modelBuilder
            .Model.GetEntityTypes()
            .Where(entityType => typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
            .ToList();

        foreach (var entityType in softDeletableEntityTypes)
        {
            // 1. Apply global query filter: entity => !entity.IsDeleted
            var parameter = Expression.Parameter(entityType.ClrType, "entity");
            var isDeletedProperty = Expression.Property(parameter, nameof(ISoftDeletable.IsDeleted));
            var notDeleted = Expression.Not(isDeletedProperty);
            var lambda = Expression.Lambda(notDeleted, parameter);
            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);

            // 2. Add performance index on IsDeleted column
            modelBuilder.Entity(entityType.ClrType).HasIndex(nameof(ISoftDeletable.IsDeleted));
        }
    }
}
