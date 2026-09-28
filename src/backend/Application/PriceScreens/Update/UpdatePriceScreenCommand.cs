using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Application.PriceScreens.Update;

/// <summary>Change a screen's name, store, look, running line, and what it shows.</summary>
/// <remarks>
/// The TV picks the change up on its next tick: the screen's cached settings go with this command's tag.
/// </remarks>
/// <param name="Announcement">A line run along the bottom; blank clears it.</param>
/// <param name="VisibleAssets">The asset keys the screen shows. Order on the screen is the catalog's.</param>
public sealed record UpdatePriceScreenCommand(
    int Id,
    string Name,
    int StoreId,
    PriceScreenTheme Theme,
    string? Announcement,
    IReadOnlyList<string> VisibleAssets
) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.PriceScreens];
}

internal sealed class UpdatePriceScreenCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdatePriceScreenCommand>
{
    public async Task<Result> Handle(UpdatePriceScreenCommand request, CancellationToken cancellationToken)
    {
        var screen = await context.PriceScreens.SingleOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
        if (screen is null)
            return Result.Failure(PriceScreenErrors.NotFound(request.Id));

        if (
            screen.StoreId != request.StoreId
            && !await context.Stores.AnyAsync(store => store.Id == request.StoreId, cancellationToken)
        )
            return Result.Failure(StoreErrors.NotFound(request.StoreId));

        screen.Name = request.Name.Trim();
        screen.StoreId = request.StoreId;
        screen.Theme = request.Theme;
        screen.Announcement = string.IsNullOrWhiteSpace(request.Announcement) ? null : request.Announcement.Trim();
        screen.VisibleAssets = request.VisibleAssets.Distinct(StringComparer.Ordinal).ToList();

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
