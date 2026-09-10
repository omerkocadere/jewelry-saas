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
/// drawers is a transfer, and that arrives with the next phase.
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

        if (await context.Vaults.AnyAsync(v => v.Id != request.Id && v.Name == name, cancellationToken))
            return Result.Failure(VaultErrors.NameAlreadyExists(name));

        vault.Name = name;
        vault.Code = request.Code?.Trim();
        vault.Description = request.Description?.Trim();
        vault.IsActive = request.IsActive;

        // Only a drawer stands in a store. This screen edits drawers; a bank account reaching it with a
        // store id would be a caller that went round the form, and Vault refuses rather than quietly
        // filing an account under a branch.
        if (vault.Kind is not VaultKind.Drawer)
            return Result.Failure(VaultErrors.NotADrawer);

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
