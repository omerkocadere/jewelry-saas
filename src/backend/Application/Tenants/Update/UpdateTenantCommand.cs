using System.Text.Json.Serialization;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.Update;

/// <summary>
/// Command to update an existing tenant (SuperAdmin only).
/// </summary>
public record UpdateTenantCommand(
    [property: JsonIgnore] int Id,
    string Name,
    string? Description,
    string? ContactEmail,
    string? ContactPhone
) : ICommand, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.Tenants];
}

public class UpdateTenantCommandHandler(IApplicationDbContext dbContext) : ICommandHandler<UpdateTenantCommand>
{
    public async Task<Result> Handle(UpdateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await dbContext
            .Tenants.IgnoreQueryFilters()
            .Where(t => t.Id == request.Id && !t.IsDeleted)
            .FirstOrDefaultAsync(cancellationToken);

        if (tenant is null)
        {
            return Result.Failure(TenantErrors.NotFound);
        }

        // Update properties
        tenant.Name = request.Name;
        tenant.Description = request.Description;
        tenant.ContactEmail = request.ContactEmail;
        tenant.ContactPhone = request.ContactPhone;

        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
