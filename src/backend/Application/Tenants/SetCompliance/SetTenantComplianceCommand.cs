using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.SetCompliance;

/// <summary>Turns the software's MASAK enforcement on or off for one tenant — see
/// <see cref="TenantSettings.ComplianceEnabled"/>.</summary>
public sealed record SetTenantComplianceCommand(int TenantId, bool Enabled) : ICommand;

public sealed class SetTenantComplianceCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<SetTenantComplianceCommand>
{
    public async Task<Result> Handle(SetTenantComplianceCommand request, CancellationToken cancellationToken)
    {
        // The platform's request: the tenant it names, read across tenants.
        var settings = await dbContext
            .TenantSettings.AcrossTenants()
            .SingleOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        if (settings is null)
            return Result.Failure(TenantErrors.NotFound);

        var turnedOn = request.Enabled && !settings.ComplianceEnabled;
        settings.ComplianceEnabled = request.Enabled;
        await dbContext.SaveChangesAsync(cancellationToken);

        // While it was off the nightly rescan passed this tenant's open accounts by and still marked the list version
        // done (OpenRelationshipRescan). Turned back on, that version counts as not rescanned, so the next run screens
        // them — every tenant's, which costs a screening row each and asks MASAK nothing.
        if (turnedOn)
            await dbContext
                .FreezeListStatuses.Where(s => s.Id == FreezeListStatus.SingletonId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastRescannedVersionId, (int?)null), cancellationToken);

        return Result.Success();
    }
}
