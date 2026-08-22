using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultMovements;

/// <summary>One drawer's history, newest first.</summary>
public sealed record GetVaultMovementsQuery : QueryParamsBase, IQuery<PaginatedList<VaultMovementDto>>, ITenantScoped
{
    public int VaultId { get; init; }

    /// <summary>
    /// Left null the list shows everything, which is how a drawer is normally read. Nullable because
    /// minimal-API binding makes a non-nullable value type on an <c>[AsParameters]</c> record
    /// <i>required</i> — the request is rejected with 400 before any initialiser runs.
    /// </summary>
    public VaultMovementType? MovementType { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }
}

internal sealed class GetVaultMovementsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVaultMovementsQuery, PaginatedList<VaultMovementDto>>
{
    public async Task<Result<PaginatedList<VaultMovementDto>>> Handle(
        GetVaultMovementsQuery request,
        CancellationToken cancellationToken
    )
    {
        var assigned = await context
            .Vaults.AsNoTracking()
            .Accessible(currentUser)
            .AnyAsync(v => v.Id == request.VaultId, cancellationToken);

        if (!assigned)
        {
            // Not-found and not-assigned collapse here on purpose: this only ever runs behind a screen
            // that already resolved the drawer, so the pair the user can actually be in is "yours" and
            // "not yours".
            var exists = await context.Vaults.AsNoTracking().AnyAsync(v => v.Id == request.VaultId, cancellationToken);

            return Result.Failure<PaginatedList<VaultMovementDto>>(
                exists ? VaultErrors.NotAssigned : VaultErrors.NotFound(request.VaultId)
            );
        }

        var page = await context
            .VaultMovements.AsNoTracking()
            .Where(m => m.VaultId == request.VaultId)
            .WhereIf(request.MovementType, m => m.MovementType == request.MovementType!.Value)
            .WhereIf(request.From, m => m.OccurredAt >= request.From!.Value)
            // Exclusive upper bound over a full day: the client sends midnight, and a movement at 14:00
            // on the last day of the range belongs in it.
            .WhereIf(request.To, m => m.OccurredAt < request.To!.Value.AddDays(1))
            .OrderByDescending(m => m.OccurredAt)
            .ThenByDescending(m => m.Id)
            .Select(m => new VaultMovementDto(
                m.Id,
                m.OccurredAt,
                new ValuableRefDto(m.Kind, m.Currency, m.Purity, m.GoldCoinId, string.Empty),
                m.Quantity,
                m.MovementType,
                m.SourceKind,
                m.SourceId,
                m.UnitPrice,
                m.Amount,
                m.ValuationCurrency,
                m.Description,
                m.ActorFullName
            ))
            .PageByAsync(request);

        // AssetKey is a switch over the four columns — computable in SQL only as a CASE chain nobody
        // would keep in step with ValuableRef. Filled after materialisation, from the one implementation.
        return Result.Success(
            page.Map(m =>
                m with
                {
                    Asset = ValuableRefDto.From(
                        ValuableRef.From(m.Asset.Kind, m.Asset.Currency, m.Asset.Purity, m.Asset.GoldCoinId)
                    ),
                }
            )
        );
    }
}
