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
    string? Description,
    /// <summary>
    /// The has gram rate the counter typed, for a write happening while the feed cannot answer.
    /// Ignored entirely whenever the feed can.
    /// </summary>
    /// <remarks>
    /// <para>One figure rather than the fiş's list: these two operations each move exactly one
    /// currency, so there is nothing to disambiguate.</para>
    ///
    /// <para><b>Entered, and the name says so.</b> The screen sends this only when it has shown
    /// somebody a field and somebody has filled it in; the feed's own figure never reaches the
    /// wire.</para>
    /// </remarks>
    decimal? EnteredPureGoldRate = null
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    /// <summary>
    /// What <see cref="EnteredPureGoldRate"/> is denominated in, or <c>null</c> when this movement
    /// asks no rate question.
    /// </summary>
    /// <remarks>
    /// Mirrors <see cref="VaultMovement.Create"/>'s self-pricing: money that names no valuation
    /// currency is valued in its own. Spelled here rather than in the validator and again in the
    /// handler, because the two answering differently would let a rate through unchecked and then
    /// seal the movement with it.
    /// </remarks>
    internal DisplayCurrency? SealCurrency =>
        (ValuationCurrency ?? (Kind == ValuableKind.Cash ? Currency : null))?.ToDisplayCurrency();

    // Writes vault movements, so the position replay behind them is now stale. It is the first
    // cached figure a drawer movement can invalidate — every other drawer figure is read live.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.VaultPosition];
}

internal sealed class RecordVaultMovementCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IGoldCoinCatalog coinCatalog,
    VaultPosting vaultPosting,
    PureGoldRates rates,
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

        // Before anything reaches the drawer: VaultPosting resolves through this same scoped
        // instance, so a rate declared here reaches the movement it writes. Declared after, it
        // would silently do nothing. The currency is the movement's own valuation currency, not the
        // tenant's display currency — a hand-posted entry can be typed in a currency the tenant does
        // not otherwise show, and there is nothing to declare against when it names none at all.
        // SealCurrency is that same answer, read off the request, so the validator that bounded the
        // figure and this line that seals with it cannot pick different currencies.
        if (request.EnteredPureGoldRate is { } entered && request.SealCurrency is { } currency)
            rates.Declare(currency, entered);

        var posted = await vaultPosting.ApplyAsync(movement, MovementBasis.Market, cancellationToken);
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

        return Result.Success(movement.Id);
    }
}
