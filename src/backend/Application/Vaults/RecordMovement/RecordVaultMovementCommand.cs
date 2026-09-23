using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.RecordMovement;

/// <summary>One valuable to record by hand, and how much of it.</summary>
/// <param name="Quantity">
/// A positive magnitude. Direction comes from the command's movement type, never from a sign — see
/// <see cref="VaultMovement.Create"/>.
/// </param>
public sealed record VaultMovementLine(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal Quantity
)
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);
}

/// <summary>
/// Records a movement against a drawer by hand — what it started with, what was put in, what was taken
/// out, or what the shop spent — for one valuable or several at once.
/// </summary>
/// <param name="Lines">
/// What moved: "3 çeyrek, 10 yarım, 2 tam" is three lines of one movement. Each valuable at most once —
/// two lines of çeyrek are far more often a double tap than a deliberate sum.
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
/// <para><b>One type, one date, one note, many valuables.</b> An opening balance of a drawer is its
/// coins, its scrap and its cash together, and the jeweler types it as one entry; the drawer's history
/// shows it as one transaction with a line per valuable. A deposit and a withdrawal are never mixed in
/// one entry — they are two events, and the history should say so.</para>
///
/// <para><b>All or nothing.</b> One line the drawer cannot cover — a withdrawal of five çeyrek from a
/// drawer holding three — refuses the whole entry. Landing the other lines would leave the jeweler to
/// work out which half of what they typed is now on the books.</para>
///
/// <para><b>A quantity and nothing else.</b> None of these is a trade, so none of them earns or loses
/// anything; there is no price to record and no rate to ask for. It is also how an admin corrects a
/// shortage a count found — see <c>VaultCount</c>.</para>
///
/// <para><b>Returns the transaction's id</b> — a hand-typed entry is a transaction of its own — which
/// is the <c>Id</c> the drawer's history lists it under and the id its number is made of
/// (<c>M{id}</c>). The movements' own ids appear nowhere a jeweler reads.</para>
/// </remarks>
public sealed record RecordVaultMovementCommand(
    int VaultId,
    VaultMovementType MovementType,
    IReadOnlyList<VaultMovementLine> Lines,
    DateTimeOffset? OccurredAt,
    string? Description
) : ICommand<int>, ITenantScoped;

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

        // The validator has already checked every line's shape; this catches the one thing it cannot —
        // a coin id that is well-formed and names nothing.
        var known = await coinCatalog.EnsureKnownAsync(
            request.Lines.SelectMany(line => line.Asset.CoinIds()),
            cancellationToken
        );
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

        var movementContext = new VaultMovementContext(
            occurredAt,
            currentUser.UserId,
            // Snapshotted, not joined: the drawer's history has to keep reading correctly after the
            // seller leaves and their user row is soft-deleted.
            currentUser.FullName,
            request.Description?.Trim()
        );

        foreach (var line in request.Lines)
        {
            var movement = VaultMovement.Create(
                transaction,
                line.Asset,
                line.Quantity,
                request.MovementType,
                movementContext
            );

            var posted = await vaultPosting.ApplyAsync(movement, cancellationToken);
            if (posted.IsFailure)
                return Result.Failure<int>(posted.Error);
        }

        try
        {
            // One SaveChanges for every line: the movements and the quantities they moved are the same
            // fact, and a drawer balance that survives without the movement explaining it is exactly
            // what the ledger promises cannot happen.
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
