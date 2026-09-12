using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.CreateVault;

/// <summary>Opens a drawer in a store, optionally with the staff who work it.</summary>
/// <param name="AssignedUserIds">
/// Who may use it. A drawer nobody is assigned to is one only an admin can reach — legitimate for a
/// safe, so it is allowed, but it is a decision rather than an oversight.
/// </param>
public sealed record CreateVaultCommand(
    string Name,
    string? Code,
    string? Description,
    int StoreId,
    IReadOnlyList<int>? AssignedUserIds
) : ICommand<int>, ITenantScoped, IVaultCardFields;

internal sealed class CreateVaultCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<CreateVaultCommand, int>
{
    public async Task<Result<int>> Handle(CreateVaultCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();

        if (!await context.Stores.AnyAsync(s => s.Id == request.StoreId, cancellationToken))
            return Result.Failure<int>(StoreErrors.NotFound(request.StoreId));

        // Checked here as well as by the unique index, so the shop reads "a vault named A already
        // exists" instead of a constraint violation.
        // Against every vault, not only the drawers: one name has to mean one place, because a
        // drawer and an account are both picked out of the same transfer list.
        if (await context.Vaults.OfAnyKind().AnyAsync(v => v.Name == name, cancellationToken))
            return Result.Failure<int>(VaultErrors.NameAlreadyExists(name));

        var vault = Vault.OpenDrawer(name, request.StoreId, request.Code?.Trim(), request.Description?.Trim());

        context.Vaults.Add(vault);

        // Saved before the assignments, which need the generated id. ITenantScoped guarantees a
        // TenantId here — this command never runs for a SuperAdmin.
        await context.SaveChangesAsync(cancellationToken);

        var assignment = await VaultAssignment.ApplyAsync(
            context,
            currentUser.TenantId!.Value,
            vault.Id,
            request.AssignedUserIds,
            timeProvider,
            cancellationToken
        );

        if (assignment.IsFailure)
            return Result.Failure<int>(assignment.Error);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(vault.Id);
    }
}
