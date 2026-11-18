namespace KuyumSmart.Application.Tenants.UpdateSellerLatitude;

/// <summary>
/// Sets how far outside the tenant's own figure a seller may close a deal.
/// </summary>
/// <remarks>
/// A tenant setting rather than a per-sale choice, and the same reasoning as the transfer mode: it is
/// a statement about how far the tenant's staff are trusted, and a seller who could pick their own would
/// make the number mean nothing.
/// </remarks>
public sealed record UpdateSellerLatitudeCommand(decimal Percent) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantSettings];
}

internal sealed class UpdateSellerLatitudeCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateSellerLatitudeCommand>
{
    public async Task<Result> Handle(UpdateSellerLatitudeCommand request, CancellationToken cancellationToken)
    {
        var settings = await dbContext.TenantSettings.SingleAsync(cancellationToken);

        settings.SellerLatitudePercent = request.Percent;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
