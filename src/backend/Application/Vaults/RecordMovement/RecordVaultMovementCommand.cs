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
/// see <see cref="VaultMovement.Create"/>.
/// </param>
/// <param name="Direction">
/// Required only for a count adjustment, which goes both ways — and a count adjustment does not
/// arrive here, so in practice this is always null. Carried because the factory's signature is the
/// one place the rule lives, and a command that quietly could not express it would be the first thing
/// to fix when counts ship.
/// </param>
/// <param name="OccurredAt">
/// When it happened at the counter. Defaults to now — a jeweler entering yesterday's float in the
/// morning needs it dated yesterday, or the day's totals are wrong for the rest of their life.
/// </param>
/// <remarks>
/// One command rather than a deposit, a withdrawal and an expense that would differ by a single enum
/// value: this mirrors the ledger's own factory, and three handlers around it would be three places
/// for the sign convention to be got wrong. The counter still shows three buttons.
/// </remarks>
public sealed record RecordVaultMovementCommand(
    int VaultId,
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity,
    VaultMovementType MovementType,
    VaultDirection? Direction,
    decimal? UnitPrice,
    decimal? Amount,
    SettlementUnit? ValuationCurrency,
    DateTimeOffset? OccurredAt,
    string? Description
) : ICommand<int>, ITenantScoped
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);
}

internal sealed class RecordVaultMovementCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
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
        // id that is well-formed and names nothing, which would put a row in the drawer that no count
        // sheet and no valuation can ever resolve.
        if (asset.Kind == ValuableKind.GoldCoin)
        {
            var coinExists = await context.GoldCoins.AnyAsync(c => c.Id == asset.GoldCoinId, cancellationToken);
            if (!coinExists)
                return Result.Failure<int>(ValuableErrors.CoinNotFound(asset.GoldCoinId!.Value));
        }

        var movement = VaultMovement.Create(
            request.VaultId,
            asset,
            request.Quantity,
            request.MovementType,
            new VaultMovementContext(
                request.OccurredAt ?? timeProvider.GetUtcNow(),
                currentUser.UserId,
                // Snapshotted, not joined: the drawer's history has to keep reading correctly after the
                // seller leaves and their user row is soft-deleted.
                currentUser.FullName,
                VaultSourceKind.Manual,
                SourceId: null,
                request.UnitPrice,
                request.Amount,
                request.ValuationCurrency,
                request.Description?.Trim()
            ),
            request.Direction
        );

        var balance = await context.VaultBalances.FirstOrDefaultAsync(
            b =>
                b.VaultId == request.VaultId
                && b.Kind == asset.Kind
                && b.Currency == asset.Currency
                && b.Purity == asset.Purity
                && b.GoldCoinId == asset.GoldCoinId,
            cancellationToken
        );

        if (balance is null)
        {
            balance = VaultBalance.Open(request.VaultId, asset);
            context.VaultBalances.Add(balance);
        }

        if (!balance.TryApply(movement))
            return Result.Failure<int>(VaultErrors.InsufficientQuantity);

        context.VaultMovements.Add(movement);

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

        return Result.Success(movement.Id);
    }
}
