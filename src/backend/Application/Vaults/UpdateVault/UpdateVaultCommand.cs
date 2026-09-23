using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.UpdateVault;

/// <summary>Renames a drawer, moves it, or closes it.</summary>
/// <param name="AssignedUserIds">
/// <c>null</c> leaves the staff alone; an empty list removes them all. An edit form that does not show
/// staff must not silently clear them.
/// </param>
/// <remarks>
/// The store can be changed but the contents travel with it, because they physically do — a drawer
/// carried to the other branch is the same drawer with the same coins in it. Moving stock <i>between</i>
/// drawers is a transfer. A store's own kasa is the exception: it stays in its store.
/// </remarks>
public sealed record UpdateVaultCommand(
    int Id,
    string Name,
    string? Code,
    string? Description,
    int StoreId,
    bool IsActive,
    IReadOnlyList<int>? AssignedUserIds
) : ICommand, ITenantScoped, IVaultCardFields;

internal sealed class UpdateVaultCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<UpdateVaultCommand>
{
    public async Task<Result> Handle(UpdateVaultCommand request, CancellationToken cancellationToken)
    {
        var vault = await context.Vaults.FirstOrDefaultAsync(v => v.Id == request.Id, cancellationToken);

        if (vault is null)
            return Result.Failure(VaultErrors.NotFound(request.Id));

        var name = request.Name.Trim();

        // Every vault, for the reason CreateVault gives: one name, one place.
        if (await context.Vaults.OfAnyKind().AnyAsync(v => v.Id != request.Id && v.Name == name, cancellationToken))
            return Result.Failure(VaultErrors.NameAlreadyExists(name));

        // Refused before anything is written, not after. Nothing persisted either way — the bail is
        // ahead of SaveChanges — but a handler that mutates a tracked entity and then declines leaves
        // the unit of work holding changes it never meant to make, and the next writer inherits them.
        //
        // Only a drawer stands in a store. This screen lists drawers only (`GetVaults`), so an account
        // reaching here went round the form; Vault refuses rather than quietly filing one in a branch.
        if (vault.Kind is not VaultKind.Drawer)
            return Result.Failure(VaultErrors.NotADrawer);

        // A store's own kasa belongs to that store; Vault.MoveTo refuses the move as well, this says
        // it in words the admin can act on. Renaming and closing it are allowed like any drawer.
        if (vault.IsStoreDefault && request.StoreId != vault.StoreId)
            return Result.Failure(VaultErrors.StoreDefaultStaysInItsStore);

        vault.Name = name;
        vault.Code = request.Code?.Trim();
        vault.Description = request.Description?.Trim();
        vault.IsActive = request.IsActive;
        vault.MoveTo(request.StoreId);

        var assignment = await VaultAssignment.ApplyAsync(
            context,
            currentUser.TenantId!.Value,
            vault.Id,
            request.AssignedUserIds,
            timeProvider,
            cancellationToken
        );

        if (assignment.IsFailure)
            return assignment;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
