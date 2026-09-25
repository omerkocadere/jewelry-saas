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

        // First, before any other field is written. Nothing persists either way — the bail is ahead of
        // SaveChanges — but a handler that mutates a tracked entity and then declines leaves the unit
        // of work holding changes it never meant to make, and the next writer inherits them. MoveTo
        // changes nothing when it refuses: an account (this screen lists drawers only, so one reaching
        // here went round the form), or a store's own kasa leaving its store. Renaming and closing a
        // kasa are allowed like any drawer.
        var moved = vault.MoveTo(request.StoreId);
        if (moved.IsFailure)
            return moved;

        vault.Name = name;
        vault.Code = request.Code?.Trim();
        vault.Description = request.Description?.Trim();
        vault.IsActive = request.IsActive;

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
