using KuyumSmart.Domain.TenantCategorySettings;

namespace KuyumSmart.Application.TenantCategorySettings.UpdateTenantCategorySetting;

public sealed record UpdateTenantCategorySettingCommand : ICommand
{
    public required int CategoryId { get; init; }

    public required decimal ProfitMargin { get; init; }
}

internal sealed class UpdateTenantCategorySettingCommandHandler(
    IApplicationDbContext context,
    ITenantService tenantService
) : ICommandHandler<UpdateTenantCategorySettingCommand>
{
    public async Task<Result> Handle(UpdateTenantCategorySettingCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantService.TenantId;

        if (!tenantId.HasValue)
        {
            return Result.Failure(TenantCategorySettingErrors.NoTenantContext);
        }

        // Verify category exists
        var categoryExists = await context.Categories.AnyAsync(c => c.Id == request.CategoryId, cancellationToken);

        if (!categoryExists)
        {
            return Result.Failure(TenantCategorySettingErrors.CategoryNotFound);
        }

        // Check if setting already exists
        var existing = await context.TenantCategorySettings.FirstOrDefaultAsync(
            tcs => tcs.CategoryId == request.CategoryId,
            cancellationToken
        );

        if (existing == null)
        {
            // Create new setting
            var newSetting = new TenantCategorySetting
            {
                CategoryId = request.CategoryId,
                ProfitMargin = request.ProfitMargin,
            };
            context.TenantCategorySettings.Add(newSetting);
        }
        else
        {
            // Update existing
            existing.ProfitMargin = request.ProfitMargin;
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
