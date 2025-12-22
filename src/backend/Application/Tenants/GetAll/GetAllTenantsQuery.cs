using KuyumSmart.Application.Tenants.Common;

namespace KuyumSmart.Application.Tenants.GetAll;

public record GetAllTenantsQuery : QueryParamsBase, IQuery<PaginatedList<TenantDto>>
{
    public bool? IsActive { get; init; }
}

public class GetAllTenantsQueryHandler(IApplicationDbContext dbContext, IUserManager userManager)
    : IQueryHandler<GetAllTenantsQuery, PaginatedList<TenantDto>>
{
    public async Task<Result<PaginatedList<TenantDto>>> Handle(
        GetAllTenantsQuery request,
        CancellationToken cancellationToken
    )
    {
        // Base query: SuperAdmin sees all tenants (exclude soft-deleted only)
        var query = dbContext.Tenants.IgnoreQueryFilters().Where(t => !t.IsDeleted);

        // Apply filters
        query = query
            .WhereIf(request.IsActive, t => t.IsActive == request.IsActive!.Value)
            .WhereIf(
                request.SearchTerm,
                t =>
                    t.Name.StartsWith(request.SearchTerm!)
                    || (t.ContactEmail != null && t.ContactEmail.StartsWith(request.SearchTerm!))
            )
            .OrderBy(request.OrderBy ?? "Created desc");

        // Project to DTO with StoreCount
        var projectedQuery = query.Select(t => new TenantDto
        {
            Id = t.Id,
            Name = t.Name,
            IsActive = t.IsActive,
            Description = t.Description,
            ContactEmail = t.ContactEmail,
            ContactPhone = t.ContactPhone,
            Created = t.Created,
            LastModified = t.LastModified,
            StoreCount = t.Stores.Count(s => !s.IsDeleted),
            UserCount = 0, // Will be populated below
        });

        // Paginate
        var paginatedResult = await projectedQuery.PageByAsync(request);

        // Get user counts for the current page only (efficient)
        var tenantIds = paginatedResult.Items.Select(t => t.Id).ToList();
        var userCounts = await userManager.GetUserCountsByTenantsAsync(tenantIds);

        // Update UserCount in DTOs (create new collection with updated items)
        var updatedItems = paginatedResult
            .Items.Select(dto => dto with { UserCount = userCounts.GetValueOrDefault(dto.Id, 0) })
            .ToList();

        // Create new PaginatedList with updated items
        var result = new PaginatedList<TenantDto>(
            updatedItems,
            paginatedResult.TotalCount,
            paginatedResult.PageNumber,
            paginatedResult.PageSize
        );

        return result;
    }
}
