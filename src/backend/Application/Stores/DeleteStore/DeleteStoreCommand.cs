using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Stores.DeleteStore;

/// <summary>
/// Soft-deletes a store, and its drawers with it.
/// </summary>
/// <remarks>
/// <para><b>Refused while it has products</b> — including deleted ones, which still point at it. They
/// are deleted or moved to another store first.</para>
///
/// <para><b>Refused while any of its drawers holds something.</b> Every store has at least one drawer —
/// its kasa is opened with it — so a store cannot go without its drawers going too, and a drawer is
/// only removed empty: a balance left behind would stay in the shop's totals with no store to stand
/// in. <c>VaultConfiguration</c>'s restrict rule does not answer this — it guards a hard delete, and
/// this one is soft.</para>
///
/// <para><b>Refused while a transfer into or out of one of its drawers is pending.</b> A pending
/// transfer's value has left its source and reached no target, so the drawers read empty while the
/// metal is still on its way. Deleting them then strands it: the transfer's drawer is gone, so it can
/// be neither accepted nor taken back, and the in-transit list stops showing it.</para>
///
/// <para><b>The drawers are soft-deleted rather than left pointing at a deleted store.</b> Their
/// movements and counts stay, and every screen that names a vault from history reads deleted ones
/// (<c>VaultNames</c>), so a fiş rung up in this store still says where its money went.</para>
/// </remarks>
public sealed record DeleteStoreCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.Stores, CacheTags.TenantReport, CacheTags.SalesReport, CacheTags.PriceScreens];
}

internal sealed class DeleteStoreCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<DeleteStoreCommand>
{
    public async Task<Result> Handle(DeleteStoreCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.IsSuperAdmin)
            return Result.Failure(StoreErrors.SuperAdminForbidden);

        var store = await context.Stores.FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);

        if (store is null)
            return Result.Failure(StoreErrors.NotFound(request.Id));

        var hasProducts = await context
            .Products.IgnoreQueryFilters()
            .AnyAsync(p => p.StoreId == request.Id, cancellationToken);

        if (hasProducts)
            return Result.Failure(StoreErrors.HasProducts);

        var drawers = await context.Vaults.Drawers().Where(v => v.StoreId == request.Id).ToListAsync(cancellationToken);
        var drawerIds = drawers.Select(v => v.Id).ToList();

        if (await context.VaultBalances.AnyAsync(b => drawerIds.Contains(b.VaultId) && b.Quantity != 0, cancellationToken))
            return Result.Failure(StoreErrors.VaultsNotEmpty);

        var hasPendingTransfer = await context.VaultTransfers.AnyAsync(
            t =>
                t.Status == VaultTransferStatus.Pending
                && (drawerIds.Contains(t.SourceVaultId) || drawerIds.Contains(t.TargetVaultId)),
            cancellationToken
        );

        if (hasPendingTransfer)
            return Result.Failure(StoreErrors.TransferPending);

        // Soft deletes, both — SoftDeleteInterceptor turns each Remove into IsDeleted/DeletedAt/DeletedBy.
        context.Vaults.RemoveRange(drawers);
        context.Stores.Remove(store);

        // A screen hangs in a store; with the store gone it has nothing to show and nowhere to be. Hard
        // deleted like any removed screen — its TV hears screen-closed and goes back to its pairing code.
        context.PriceScreens.RemoveRange(
            await context.PriceScreens.Where(s => s.StoreId == request.Id).ToListAsync(cancellationToken)
        );

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
