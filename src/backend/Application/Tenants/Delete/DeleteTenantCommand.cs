using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.Delete;

/// <summary>
/// Command to soft-delete a tenant (SuperAdmin only).
/// This will cascade soft-delete to all related entities (users, stores, products).
/// </summary>
public record DeleteTenantCommand(int Id) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.Tenants];
}

public class DeleteTenantCommandHandler(IApplicationDbContext dbContext) : ICommandHandler<DeleteTenantCommand>
{
    public async Task<Result> Handle(DeleteTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await dbContext
            .Tenants.IgnoreQueryFilters()
            .Where(t => t.Id == request.Id && !t.IsDeleted)
            .FirstOrDefaultAsync(cancellationToken);

        if (tenant is null)
        {
            return Result.Failure(TenantErrors.NotFound);
        }

        // Remove the entity - SoftDeleteInterceptor will:
        // 1. Convert to soft delete (set IsDeleted, DeletedAt, DeletedBy)
        // 2. Cascade soft-delete to Users, Stores, and Products
        dbContext.Tenants.Remove(tenant);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
