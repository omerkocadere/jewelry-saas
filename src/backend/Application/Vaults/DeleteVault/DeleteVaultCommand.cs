using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.DeleteVault;

/// <summary>Deletes a drawer nothing refers to — one opened by mistake, or never used.</summary>
/// <remarks>
/// <para><b>Refused once anything names it</b> (<see cref="VaultHistory"/>): a drawer with a history is
/// closed instead, which keeps the history and every balance and stops new movements. Deleting it would
/// leave the movements, the fişler and the counts that explain where the money went pointing at a
/// drawer nobody can open.</para>
///
/// <para><b>Refused for a store's own kasa, history or not.</b> It goes with its store
/// (<c>DeleteStoreCommand</c>) and no other way — every store keeps exactly one, and the counter starts
/// on it.</para>
///
/// <para><b>Soft-deleted</b>, like every vault: gone from every list, and the name is free again — the
/// unique name index ignores deleted rows. Its staff are unassigned with it, because an assignment is
/// who may open a drawer and there is no drawer left to open. Bank accounts are not deleted here; they
/// have their own screen.</para>
/// </remarks>
public sealed record DeleteVaultCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteVaultCommandHandler(IApplicationDbContext context) : ICommandHandler<DeleteVaultCommand>
{
    public async Task<Result> Handle(DeleteVaultCommand request, CancellationToken cancellationToken)
    {
        var vault = await context.Vaults.FirstOrDefaultAsync(v => v.Id == request.Id, cancellationToken);

        if (vault is null)
            return Result.Failure(VaultErrors.NotFound(request.Id));

        if (vault.Kind is not VaultKind.Drawer)
            return Result.Failure(VaultErrors.NotADrawer);

        if (vault.IsStoreDefault)
            return Result.Failure(VaultErrors.StoreKasaCannotBeDeleted);

        var untouched = await context
            .Vaults.WithoutHistory(context)
            .AnyAsync(v => v.Id == vault.Id, cancellationToken);

        if (!untouched)
            return Result.Failure(VaultErrors.HasHistory);

        var staff = await context.VaultUsers.Where(vu => vu.VaultId == vault.Id).ToListAsync(cancellationToken);

        context.VaultUsers.RemoveRange(staff);
        context.Vaults.Remove(vault);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
