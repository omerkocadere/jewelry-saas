using KuyumSmart.Domain.TenantCategorySettings;

namespace KuyumSmart.Application.TenantCategorySettings.RemoveTenantCategorySetting;

public sealed record RemoveTenantCategorySettingCommand : ICommand, ITenantScoped
{
    public required int CategoryId { get; init; }
}

internal sealed class RemoveTenantCategorySettingCommandHandler(
    IApplicationDbContext context,
    ITenantService tenantService
) : ICommandHandler<RemoveTenantCategorySettingCommand>
{
    public async Task<Result> Handle(RemoveTenantCategorySettingCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantService.TenantId;

        if (!tenantId.HasValue)
        {
            return Result.Failure(TenantCategorySettingErrors.NoTenantContext);
        }

        // Find existing setting
        var existing = await context.TenantCategorySettings.FirstOrDefaultAsync(
            tcs => tcs.CategoryId == request.CategoryId,
            cancellationToken
        );

        // If no override exists, nothing to do (success)
        if (existing == null)
        {
            return Result.Success();
        }

        // Remove the override
        context.TenantCategorySettings.Remove(existing);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
