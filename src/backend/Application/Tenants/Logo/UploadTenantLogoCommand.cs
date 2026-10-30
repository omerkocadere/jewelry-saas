namespace KuyumSmart.Application.Tenants.Logo;

/// <summary>Set or replace the tenant's logo — the one its price screens draw in their header.</summary>
/// <remarks>
/// The new logo is stored before the tenant row points at it, and the old one is deleted only after
/// the row has moved: a failure at any step leaves the tenant with a working logo, never a broken link.
/// </remarks>
public sealed record UploadTenantLogoCommand(Stream Content) : ICommand<string>, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.PriceScreens];
}

internal sealed class UploadTenantLogoCommandHandler(
    IApplicationDbContext context,
    ITenantLogoStorage logos,
    ICloudFrontSigningService urlSigner,
    ICurrentUser currentUser
) : ICommandHandler<UploadTenantLogoCommand, string>
{
    public async Task<Result<string>> Handle(UploadTenantLogoCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        var tenant = await context.Tenants.SingleAsync(t => t.Id == tenantId, cancellationToken);

        var saved = await logos.SaveAsync(tenantId, request.Content, cancellationToken);
        if (saved.IsFailure)
            return Result.Failure<string>(saved.Error);

        var previous = tenant.LogoImageKey;
        tenant.LogoImageKey = saved.Value;
        await context.SaveChangesAsync(cancellationToken);

        if (previous is not null)
            await logos.DeleteAsync(previous, cancellationToken);

        return urlSigner.GetSignedUrl(saved.Value);
    }
}
