using KuyumSmart.Application.PriceScreens.Common;
using KuyumSmart.Domain.PriceScreens;
using KuyumSmart.Domain.Stores;

namespace KuyumSmart.Application.PriceScreens.Pair;

/// <summary>A tenant admin types the code a TV shows, and the TV becomes one of the tenant's screens.</summary>
/// <remarks>
/// <para><b>The screen is made before the code is claimed</b>, because the claim has to name it. If the
/// code slipped away in between — expired, or another admin claimed it a heartbeat earlier — the new
/// screen is removed again and the admin is told the code is gone, so no screen exists that no TV holds.</para>
///
/// <para>A refused store leaves the code waiting: the admin can pick the right store and try again
/// without walking back to the TV.</para>
/// </remarks>
/// <param name="Code">The six digits on the TV.</param>
/// <param name="StoreId">The branch the TV hangs in — one of the admin's own.</param>
/// <param name="Name">What the admin calls it: "Vitrin TV", "Kasa arkası".</param>
public sealed record PairPriceScreenCommand(string Code, int StoreId, string Name)
    : ICommand<int>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.PriceScreens];
}

internal sealed class PairPriceScreenCommandHandler(
    IApplicationDbContext context,
    IPriceScreenPairings pairings,
    IGoldCoinCatalog coinCatalog,
    ICurrentUser currentUser
) : ICommandHandler<PairPriceScreenCommand, int>
{
    public async Task<Result<int>> Handle(PairPriceScreenCommand request, CancellationToken cancellationToken)
    {
        if (!pairings.IsPending(request.Code))
            return Result.Failure<int>(PriceScreenErrors.PairingCodeNotFound);

        // The tenant filter narrows Stores to this tenant, so another tenant's store id finds nothing.
        if (!await context.Stores.AnyAsync(store => store.Id == request.StoreId, cancellationToken))
            return Result.Failure<int>(StoreErrors.NotFound(request.StoreId));

        var coins = await coinCatalog.AllAsync(cancellationToken);

        // TenantId is the data scope's, stamped when the row is added (ApplicationDbContext), as on every tenant row.
        var screen = new PriceScreen
        {
            StoreId = request.StoreId,
            Name = request.Name.Trim(),
            VisibleAssets = PriceScreenDefaults.VisibleAssets(coins.Values),
        };

        context.PriceScreens.Add(screen);
        await context.SaveChangesAsync(cancellationToken);

        if (pairings.Claim(request.Code, new PairedScreen(currentUser.TenantId!.Value, request.StoreId, screen.Id)))
            return Result.Success(screen.Id);

        context.PriceScreens.Remove(screen);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Failure<int>(PriceScreenErrors.PairingCodeNotFound);
    }
}
