using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.UpdateLabelDefaults;

public sealed record UpdateTenantLabelDefaultsCommand(
    LabelType? DefaultLabelType,
    LabelSheetSize? DefaultLabelSheetSize
) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.LabelDefaults];
}

internal sealed class UpdateTenantLabelDefaultsCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<UpdateTenantLabelDefaultsCommand>,
        ITenantScoped
{
    public async Task<Result> Handle(UpdateTenantLabelDefaultsCommand request, CancellationToken cancellationToken)
    {
        var settings = await context
            .TenantSettings.Where(s => s.TenantId == currentUser.TenantId!.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
            return Result.Failure(TenantErrors.NotFound);

        settings.DefaultLabelType = request.DefaultLabelType;
        settings.DefaultLabelSheetSize = request.DefaultLabelSheetSize;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
