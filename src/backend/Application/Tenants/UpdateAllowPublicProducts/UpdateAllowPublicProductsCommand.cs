namespace KuyumSmart.Application.Tenants.UpdateAllowPublicProducts;

public sealed record UpdateAllowPublicProductsCommand(bool AllowPublicProducts)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantSettings];
}

internal sealed class UpdateAllowPublicProductsCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateAllowPublicProductsCommand>
{
    public async Task<Result> Handle(UpdateAllowPublicProductsCommand request, CancellationToken cancellationToken)
    {
        var settings = await dbContext.TenantSettings.SingleAsync(cancellationToken);

        settings.AllowPublicProducts = request.AllowPublicProducts;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
