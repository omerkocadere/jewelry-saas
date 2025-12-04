using KuyumSmart.Application.Tenants.Common;

namespace KuyumSmart.Application.Tenants.GetAll;

/// <summary>
/// Query to retrieve all tenants (SuperAdmin only).
/// </summary>
public record GetAllTenantsQuery(bool IncludeInactive = false) : IQuery<IReadOnlyList<TenantDto>>;

public class GetAllTenantsQueryHandler(IApplicationDbContext dbContext, IUserManager userManager)
    : IQueryHandler<GetAllTenantsQuery, IReadOnlyList<TenantDto>>
{
    public async Task<Result<IReadOnlyList<TenantDto>>> Handle(
        GetAllTenantsQuery request,
        CancellationToken cancellationToken
    )
    {
        var query = dbContext
            .Tenants.IgnoreQueryFilters() // SuperAdmin needs to see all tenants including soft-deleted
            .Where(t => !t.IsDeleted) // Exclude soft-deleted
            .AsQueryable();

        if (!request.IncludeInactive)
        {
            query = query.Where(t => t.IsActive);
        }

        // First, get the tenant data
        var tenants = await query
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.IsActive,
                t.Description,
                t.ContactEmail,
                t.ContactPhone,
                t.Created,
                t.LastModified,
                StoreCount = t.Stores.Count(s => !s.IsDeleted),
            })
            .OrderBy(t => t.Name)
            .ToListAsync(cancellationToken);

        // Get user counts in a single query
        var tenantIds = tenants.Select(t => t.Id).ToList();
        var userCounts = await userManager.GetUserCountsByTenantsAsync(tenantIds);

        // Map to DTOs with user counts
        var result = tenants
            .Select(t => new TenantDto
            {
                Id = t.Id,
                Name = t.Name,
                IsActive = t.IsActive,
                Description = t.Description,
                ContactEmail = t.ContactEmail,
                ContactPhone = t.ContactPhone,
                Created = t.Created,
                LastModified = t.LastModified,
                StoreCount = t.StoreCount,
                UserCount = userCounts.GetValueOrDefault(t.Id, 0),
            })
            .ToList();

        return Result.Success<IReadOnlyList<TenantDto>>(result);
    }
}
