using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.SetCompliance;

/// <summary>Turns the software's MASAK enforcement on or off for one shop — see
/// <see cref="TenantSettings.ComplianceEnabled"/>.</summary>
public sealed record SetTenantComplianceCommand(int TenantId, bool Enabled) : ICommand;

public sealed class SetTenantComplianceCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<SetTenantComplianceCommand>
{
    public async Task<Result> Handle(SetTenantComplianceCommand request, CancellationToken cancellationToken)
    {
        // A platform admin has no shop, so the tenant filter would hide every row.
        var settings = await dbContext
            .TenantSettings.IgnoreQueryFilters([QueryFilters.Tenant])
            .SingleOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        if (settings is null)
            return Result.Failure(TenantErrors.NotFound);

        if (settings.ComplianceEnabled == request.Enabled)
            return Result.Success();

        settings.ComplianceEnabled = request.Enabled;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
