using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.Create;

/// <summary>
/// Command to create a new tenant (SuperAdmin only).
/// </summary>
public record CreateTenantCommand(
    string Name,
    string? Description = null,
    string? ContactEmail = null,
    string? ContactPhone = null
) : ICommand<int>;

public class CreateTenantCommandHandler(IApplicationDbContext dbContext) : ICommandHandler<CreateTenantCommand, int>
{
    public async Task<Result<int>> Handle(CreateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = new Tenant
        {
            Name = request.Name,
            Description = request.Description,
            ContactEmail = request.ContactEmail,
            ContactPhone = request.ContactPhone,
            IsActive = true,
        };

        dbContext.Tenants.Add(tenant);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success(tenant.Id);
    }
}
