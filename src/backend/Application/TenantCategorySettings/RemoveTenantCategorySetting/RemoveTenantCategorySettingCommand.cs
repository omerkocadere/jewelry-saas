namespace KuyumSmart.Application.TenantCategorySettings.RemoveTenantCategorySetting;

public sealed record RemoveTenantCategorySettingCommand(int CategoryId) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantCategorySettings];
}

internal sealed class RemoveTenantCategorySettingCommandHandler(IApplicationDbContext context)
    : ICommandHandler<RemoveTenantCategorySettingCommand>
{
    public async Task<Result> Handle(RemoveTenantCategorySettingCommand request, CancellationToken cancellationToken)
    {
        // Find existing setting
        var existing = await context.TenantCategorySettings.FirstOrDefaultAsync(
            tcs => tcs.CategoryId == request.CategoryId,
            cancellationToken
        );

        // If no override exists, nothing to do (success)
        if (existing is null)
        {
            return Result.Success();
        }

        // Remove the override
        context.TenantCategorySettings.Remove(existing);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
