using KuyumSmart.Application.Common.Interfaces.Services;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.RecordMovement;

/// <summary>
/// Records one movement against a drawer by hand — what it started with, money put in, money taken
/// out, or something the shop spent.
/// </summary>
/// <param name="Quantity">
/// A positive magnitude. Direction comes from <paramref name="MovementType"/>, never from a sign —
/// see <see cref="VaultMovement.Create"/>. Every type a person may record has a direction of its own,
/// so there is no direction to send.
/// </param>
/// <param name="OccurredAt">
/// When it happened at the counter. Defaults to now — a jeweler entering yesterday's float in the
/// morning needs it dated yesterday, or the day's totals are wrong for the rest of their life.
/// </param>
/// <remarks>
/// <para>One command rather than a deposit, a withdrawal and an expense that would differ by a single
/// enum value: this mirrors the ledger's own factory, and three handlers around it would be three
/// places for the sign convention to be got wrong. The counter still shows three buttons.</para>
///
/// <para><b>A quantity and nothing else.</b> None of these is a trade, so none of them earns or loses
/// anything; there is no price to record and no rate to ask for. It is also how an admin corrects a
/// shortage a count found — see <c>VaultCount</c>.</para>
///
/// <para><b>Returns the transaction's id</b> — a hand-typed movement is a transaction of its own — which
/// is the <c>Id</c> the drawer's history lists it under and the id its number is made of
/// (<c>M{id}</c>). The movement's own id appears nowhere a jeweler reads.</para>
/// </remarks>
public sealed record RecordVaultMovementCommand(
    int VaultId,
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    VaultMovementType MovementType,
    DateTimeOffset? OccurredAt,
    string? Description
) : ICommand<int>, ITenantScoped
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);
}

internal sealed class RecordVaultMovementCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog,
    VaultPosting vaultPosting,
    TimeProvider timeProvider
) : ICommandHandler<RecordVaultMovementCommand, int>
{
    public async Task<Result<int>> Handle(RecordVaultMovementCommand request, CancellationToken cancellationToken)
    {
        if (!request.MovementType.IsRecordableByHand())
            return Result.Failure<int>(VaultErrors.MovementTypeNotRecordable(request.MovementType));

        var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, request.VaultId, cancellationToken);
        if (vaultResult.IsFailure)
            return Result.Failure<int>(vaultResult.Error);

        var asset = request.Asset;

        // The validator has already checked the shape; this catches the one thing it cannot — a coin
        // id that is well-formed and names nothing.
        var known = await coinCatalog.EnsureKnownAsync(asset.CoinIds(), cancellationToken);
        if (known.IsFailure)
            return Result.Failure<int>(known.Error);

        var occurredAt = request.OccurredAt ?? timeProvider.GetUtcNow();

        // Typed in by hand, so a transaction of its own — nothing else will ever belong to it.
        var transaction = await vaultPosting.EnsureTransactionAsync(
            request.VaultId,
            VaultSourceKind.Manual,
            sourceId: null,
            occurredAt,
            cancellationToken
        );

        var movement = VaultMovement.Create(
            transaction,
            asset,
            request.Quantity,
            request.MovementType,
            new VaultMovementContext(
                occurredAt,
                currentUser.UserId,
                // Snapshotted, not joined: the drawer's history has to keep reading correctly after the
                // seller leaves and their user row is soft-deleted.
                currentUser.FullName,
                request.Description?.Trim()
            )
        );

        var posted = await vaultPosting.ApplyAsync(movement, cancellationToken);
        if (posted.IsFailure)
            return Result.Failure<int>(posted.Error);

        try
        {
            // One SaveChanges: the movement and the quantity it moved are the same fact, and a drawer
            // balance that survives without the movement explaining it is exactly what the ledger
            // promises cannot happen.
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two sellers moved this drawer at once and this one lost the race. Retry, do not merge —
            // the quantity this handler read is stale, and merging would invent metal.
            return Result.Failure<int>(VaultErrors.BalanceChanged);
        }

        return Result.Success(transaction.Id);
    }
}
