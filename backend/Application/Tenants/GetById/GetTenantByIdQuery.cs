using KuyumSmart.Application.Tenants.Common;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.GetById;

/// <summary>
/// Query to retrieve a specific tenant by ID (SuperAdmin only).
/// </summary>
public record GetTenantByIdQuery(int Id) : IQuery<TenantDto>;

public class GetTenantByIdQueryHandler(IApplicationDbContext dbContext, IUserManager userManager)
    : IQueryHandler<GetTenantByIdQuery, TenantDto>
{
    public async Task<Result<TenantDto>> Handle(GetTenantByIdQuery request, CancellationToken cancellationToken)
    {
        var tenant = await dbContext
            .Tenants.IgnoreQueryFilters()
            .Where(t => t.Id == request.Id && !t.IsDeleted)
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
            .FirstOrDefaultAsync(cancellationToken);

        if (tenant is null)
        {
            return Result.Failure<TenantDto>(TenantErrors.NotFound);
        }

        var userCount = await userManager.CountUsersByTenantAsync(tenant.Id);

        return Result.Success(
            new TenantDto
            {
                Id = tenant.Id,
                Name = tenant.Name,
                IsActive = tenant.IsActive,
                Description = tenant.Description,
                ContactEmail = tenant.ContactEmail,
                ContactPhone = tenant.ContactPhone,
                Created = tenant.Created,
                LastModified = tenant.LastModified,
                StoreCount = tenant.StoreCount,
                UserCount = userCount,
            }
        );
    }
}
