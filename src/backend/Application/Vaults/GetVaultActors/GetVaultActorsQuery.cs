using KuyumSmart.Application.Vaults.Common;

namespace KuyumSmart.Application.Vaults.GetVaultActors;

/// <summary>
/// Everyone who ever recorded a movement on the drawers a history covers — the history screen's person
/// picker.
/// </summary>
/// <remarks>
/// <para><b>Read off the movements, and that is the point.</b> The history has to keep reading after a
/// seller leaves, so the people to choose from are the ones the ledger names, not the drawer's users of
/// today: a person who has left is still one whose entries somebody wants to look through. The
/// drawer's users (<c>GetVaultUsersQuery</c>) are who may work it now, a different question.</para>
///
/// <para><b>The id is the key, the name only its label.</b> The name on a movement is a snapshot, so
/// one person can appear under two names after a rename, and two people can share one. Grouping by id
/// and labelling with the name of the person's latest movement answers both. A movement the system
/// wrote itself has no actor and no row here.</para>
///
/// <para>One pass down the <c>(VaultId, ActorId, …)</c> index — the same one the history's person
/// filter seeks — grouped as it is read. <b>Not cacheable</b>: it changes on the first movement of
/// someone new, it costs one pass, and a stale picker beside a live list is the inconsistency the
/// screen exists to remove.</para>
///
/// <para><b>Which drawers is <see cref="VaultScope"/>'s answer</b> — one vault, one store's drawers, or
/// every drawer the reader may work — the same one the history it picks for asks. Someone who recorded
/// on two of them is one person, once.</para>
/// </remarks>
public sealed record GetVaultActorsQuery(int? VaultId = null, int? StoreId = null)
    : IQuery<IReadOnlyList<VaultActorOptionDto>>,
        ITenantScoped,
        IVaultScope;

internal sealed class GetVaultActorsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVaultActorsQuery, IReadOnlyList<VaultActorOptionDto>>
{
    public async Task<Result<IReadOnlyList<VaultActorOptionDto>>> Handle(
        GetVaultActorsQuery request,
        CancellationToken cancellationToken
    )
    {
        var scope = await VaultScope.ResolveAsync(context, currentUser, request, cancellationToken);

        if (scope.IsFailure)
            return Result.Failure<IReadOnlyList<VaultActorOptionDto>>(scope.Error);

        var people = await Actors(context, scope.Value).ToListAsync(cancellationToken);

        IReadOnlyList<VaultActorOptionDto> options =
        [
            .. people.OrderBy(p => p.FullName, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id),
        ];

        return Result.Success(options);
    }

    /// <summary>The drawers' people, one row each, labelled by their latest movement's name.</summary>
    internal static IQueryable<VaultActorOptionDto> Actors(IApplicationDbContext context, IReadOnlyList<int> vaultIds) =>
        context
            .VaultMovements.AsNoTracking()
            .Where(m => vaultIds.Contains(m.VaultId) && m.ActorId != null)
            .GroupBy(m => m.ActorId!.Value)
            .Select(g => new VaultActorOptionDto(
                g.Key,
                g.OrderByDescending(m => m.OccurredAt)
                    .ThenByDescending(m => m.Id)
                    .Select(m => m.ActorFullName)
                    .First()
            ));
}
