namespace KuyumSmart.Application.Tenants.Logo;

/// <summary>Remove the tenant's logo; its price screens show the tenant's name in its place.</summary>
public sealed record RemoveTenantLogoCommand : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.PriceScreens];
}

internal sealed class RemoveTenantLogoCommandHandler(
    IApplicationDbContext context,
    ITenantLogoStorage logos,
    ICurrentUser currentUser
) : ICommandHandler<RemoveTenantLogoCommand>
{
    public async Task<Result> Handle(RemoveTenantLogoCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var tenant = await context.Tenants.SingleAsync(t => t.Id == tenantId, cancellationToken);

        if (tenant.LogoImageKey is not { } key)
            return Result.Success();

        tenant.LogoImageKey = null;
        await context.SaveChangesAsync(cancellationToken);
        await logos.DeleteAsync(key, cancellationToken);

        return Result.Success();
    }
}
