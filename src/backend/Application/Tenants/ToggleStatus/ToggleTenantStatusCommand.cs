using System.Text.Json.Serialization;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.ToggleStatus;

/// <summary>
/// Command to activate or deactivate a tenant (SuperAdmin only).
/// </summary>
public record ToggleTenantStatusCommand([property: JsonIgnore] int Id, bool IsActive) : ICommand;

public class ToggleTenantStatusCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<ToggleTenantStatusCommand>
{
    public async Task<Result> Handle(ToggleTenantStatusCommand request, CancellationToken cancellationToken)
    {
        var tenant = await dbContext
            .Tenants.IgnoreQueryFilters()
            .Where(t => t.Id == request.Id && !t.IsDeleted)
            .FirstOrDefaultAsync(cancellationToken);

        if (tenant is null)
        {
            return Result.Failure(TenantErrors.NotFound);
        }

        tenant.IsActive = request.IsActive;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
