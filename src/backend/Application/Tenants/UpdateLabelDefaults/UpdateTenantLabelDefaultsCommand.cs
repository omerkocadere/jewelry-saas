namespace KuyumSmart.Application.Tenants.UpdateLabelDefaults;

public sealed record UpdateTenantLabelDefaultsCommand(
    LabelType? DefaultLabelType,
    LabelSheetSize? DefaultLabelSheetSize
) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantSettings];
}

internal sealed class UpdateTenantLabelDefaultsCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdateTenantLabelDefaultsCommand>
{
    public async Task<Result> Handle(UpdateTenantLabelDefaultsCommand request, CancellationToken cancellationToken)
    {
        var settings = await context.TenantSettings.SingleAsync(cancellationToken);

        settings.DefaultLabelType = request.DefaultLabelType;
        settings.DefaultLabelSheetSize = request.DefaultLabelSheetSize;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
