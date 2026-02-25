using KuyumSmart.Domain.TenantCategorySettings;

namespace KuyumSmart.Application.TenantCategorySettings.UpdateTenantCategorySetting;

public sealed record UpdateTenantCategorySettingCommand(int CategoryId, decimal ProfitMargin)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantCategorySettings];
}

internal sealed class UpdateTenantCategorySettingCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdateTenantCategorySettingCommand>
{
    public async Task<Result> Handle(UpdateTenantCategorySettingCommand request, CancellationToken cancellationToken)
    {
        // Verify category exists (automatically filtered by tenant via global filter)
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

        if (existing is null)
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
