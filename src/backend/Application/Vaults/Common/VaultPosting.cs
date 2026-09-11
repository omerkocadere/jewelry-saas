using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.Common;

/// <summary>
/// Puts a movement into a drawer: stamps what it was worth in fine gold, finds or opens the balance
/// row it belongs to, applies it, and queues both for the same <c>SaveChanges</c>.
/// </summary>
/// <remarks>
/// <para>The single writer, so that a movement and the quantity it moved are always one fact. A
/// drawer balance that survives without the movement explaining it is exactly what the ledger
/// promises cannot happen, and it only takes one caller forgetting the second half.</para>
///
/// <para><b>The has seal lives here for the same reason, and it is the stronger case.</b> A balance
/// can be recomputed from the movements; a rate cannot be recovered at all. If the stamp sat beside
/// each caller instead, the day one of them forgot it would be a permanent hole in the drawer's cost
/// basis, discovered months later by a report that quietly understates. Here there is one place, and
/// a new movement type inherits it without anyone deciding to.</para>
///
/// <para><b>Already-tracked rows come first.</b> One fiş can carry two lira tenders, and a second
/// database lookup would return a fresh untracked row for a balance this unit of work has already
/// changed — EF would then insert a duplicate against the unique index, or apply only the last
/// movement. <c>Local</c> is what keeps a multi-line document adding up.</para>
///
/// <para>A service rather than a static helper because state has to survive across the calls within
/// one unit of work — the carrying costs below, not the rate, which now lives in
/// <see cref="PureGoldRates"/> instead. Scoped, alongside the <see cref="IApplicationDbContext"/> it
/// writes through and the <see cref="PureGoldRates"/> it reads from.</para>
/// </remarks>
internal sealed class VaultPosting(IApplicationDbContext context, PureGoldRates rates)
{
    /// <summary>
    /// What each valuable was held at when this unit of work first asked.
    /// </summary>
    /// <remarks>
    /// <para><b>A fiş is one moment, and this is what makes that true rather than merely intended.</b>
    /// Its lines already share one sealed has rate; they share one carrying average for the same
    /// reason. Answering afresh after the fiş had posted a line would measure its second payout
    /// against a position its first payout had already moved, and the two lines would report gains
    /// from different moments of the same transaction.</para>
    ///
    /// <para><b>Decimals, deliberately, and not the rows they came from.</b>
    /// <c>ExecuteInTransactionAsync</c> clears the change tracker before each attempt, so anything
    /// held here that was an <i>entity</i> would come back detached on a replay — and a detached row
    /// answers reads normally while silently persisting nothing. A number cannot detach, so the worst
    /// a replay does to this cache is keep it. The position rows themselves are asked of
    /// <see cref="VaultPositions.ForAsync"/> every time for precisely that reason: its
    /// <c>Local</c>-first lookup is the change tracker's own cache, and the change tracker is what
    /// the replay clears.</para>
    ///
    /// <para><b>What a replay does keep, honestly stated.</b> These figures are <i>not</i> re-read on
    /// a retry. Our own rolled-back attempt restores the rows they describe, so against that alone
    /// they are still right; a <i>concurrent</i> commit landing between the two attempts would not be
    /// seen, and the second attempt would advance a freshly-read position while measuring against an
    /// average from before that commit. Bounded by the retry window, off by whatever that commit
    /// moved, and traded against the invariant above — clearing it would let the lines of one fiş be
    /// measured from different moments, which is the failure this cache exists to prevent and the
    /// commoner of the two by far.</para>
    /// </remarks>
    private readonly Dictionary<ValuableRef, decimal?> _carrying = [];

    /// <summary>
    /// What the shop holds of every valuable, read once for this unit of work.
    /// </summary>
    /// <remarks>
    /// Decimals rather than rows, for the reason <see cref="_carrying"/> gives: a replay clears the
    /// change tracker, and a number cannot detach.
    /// </remarks>
    private Dictionary<ValuableRef, decimal>? _held;

    /// <summary>The vaults this unit of work has posted into, so the kind rule costs no extra read.</summary>
    /// <remarks>
    /// Entities rather than decimals, unlike the two caches above — and safe where those are not,
    /// because this one is only ever <i>read</i>. A replay's <c>ChangeTracker.Clear</c> would leave a
    /// detached vault here, and a detached entity answers reads normally; what it cannot do is
    /// persist, which nothing asks of it. Cleared alongside, so the next attempt re-reads anyway.
    /// </remarks>
    private readonly Dictionary<int, Vault?> _vaults = [];

    /// <summary>
    /// The vault a movement is going into, or <c>null</c> when the tenant has no such vault.
    /// </summary>
    /// <remarks>
    /// <c>Local</c> first, like every other lookup here: every caller has already loaded the vault it
    /// is writing to — through <c>VaultAccess.FindWritableAsync</c>, a settlement-account dictionary,
    /// or a transfer's two ends — so in practice this issues no query at all.
    /// </remarks>
    private async Task<Vault?> VaultOfAsync(int vaultId, CancellationToken cancellationToken)
    {
        if (_vaults.TryGetValue(vaultId, out var cached))
            return cached;

        var vault =
            context.Vaults.Local.FirstOrDefault(v => v.Id == vaultId)
            ?? await context.Vaults.FirstOrDefaultAsync(v => v.Id == vaultId, cancellationToken);

        _vaults[vaultId] = vault;

        return vault;
    }

    /// <summary>
    /// What one unit of <paramref name="asset"/> is held at, in grams of fine gold.
    /// </summary>
    /// <returns>
    /// <c>null</c> when the drawer cannot account for the whole holding — something arrived with no
    /// figure on it, or the position disagrees with the balances. The caller leaves its line uncosted;
    /// zero would report the metal as acquired for free and turn its whole value into profit.
    /// </returns>
    /// <remarks>
    /// <b>Asked of the writer, deliberately.</b> The figure a fiş measures a payout against and the
    /// figure the movement is relieved at have to be the same one — and here they are the same read,
    /// because this caches the row and <see cref="ApplyAsync"/> advances that same row. Asking a
    /// separate reader would be two answers again, which is the whole thing this design removes.
    /// </remarks>
    public async Task<decimal?> CarryingUnitCostAsync(ValuableRef asset, CancellationToken cancellationToken)
    {
        if (_carrying.TryGetValue(asset, out var cached))
            return cached;

        var position = await VaultPositions.ForAsync(context, asset, cancellationToken);
        var held = await LedgerQuantityAsync(asset, cancellationToken);

        var unit = VaultPositionMath.CarryingUnitCost(position.Snapshot, held);
        _carrying[asset] = unit;

        return unit;
    }

    /// <summary>
    /// What the shop actually holds of one valuable — <see cref="VaultLedgerReads.HeldAsync"/>.
    /// </summary>
    /// <remarks>
    /// <para>The position is checked against this rather than trusted over it — <c>VaultBalance</c> is
    /// the authority on what is in a çekmece, and a cost that covers less than the metal present is
    /// not a rough average but a figure about nothing.</para>
    ///
    /// <para><b>Every valuable in one read, on the first ask.</b> Per-asset it was a tenant-wide
    /// aggregate each time — a three-line fiş, three scans of every drawer's row. Reading the set once
    /// also states the invariant this class already keeps for <see cref="_carrying"/>: a fiş is one
    /// moment, so its lines are measured against one picture of the shop rather than several.</para>
    /// </remarks>
    private async Task<decimal> LedgerQuantityAsync(ValuableRef asset, CancellationToken cancellationToken)
    {
        _held ??= await VaultLedgerReads.HeldAsync(context, cancellationToken);

        return _held.GetValueOrDefault(asset);
    }

    /// <summary>Puts one movement into its drawer, sealing and costing it on the way in.</summary>
    /// <returns>
    /// <see cref="VaultErrors.InsufficientQuantity"/> when the drawer does not hold enough to take
    /// the movement out. A state conflict, not a validation failure: the request was well formed and
    /// would have worked a minute ago.
    /// </returns>
    /// <param name="basis">
    /// How to value this movement — see <see cref="MovementBasis"/>. Required rather than defaulted:
    /// the seal cannot be recovered afterwards, and a caller that has a book value or an original to
    /// carry has to say so at the moment it knows. <c>MovementBasis.Market</c> is the ordinary answer
    /// and says out loud that today's rate is meant.
    /// </param>
    public async Task<Result> ApplyAsync(
        VaultMovement movement,
        MovementBasis basis,
        CancellationToken cancellationToken
    )
    {
        var asset = movement.Asset;

        // A bank account holds only its own money, and that is asked here rather than at each caller
        // for the reason "nothing enters uncosted" is, below: it was written at two of the six posting
        // paths, and the four that forgot it accepted 22-ayar hurda into a Garanti account. VaultBalance
        // keeps a row for every valuable a vault has ever held, so the mistake outlives its correction.
        //
        // Both directions: a departure the account could never have held describes a balance that never
        // existed. CreateVaultTransferCommand still asks the same question up front, because it can see
        // the far end of the transfer and this cannot.
        if (await VaultOfAsync(movement.VaultId, cancellationToken) is { } vault && !vault.Holds(asset))
            return Result.Failure(VaultErrors.BankHoldsOnlyItsOwnMoney);

        // A count neither bought nor sold: both its halves are already in has, so it needs no rate and
        // asks for none. See VaultMovement.Adjust for why a surplus enters at the average rather than
        // at nothing.
        if (movement.MovementType == VaultMovementType.CountAdjustment)
        {
            movement.Adjust(
                movement.Quantity > 0m
                    ? await CarryingUnitCostAsync(asset, cancellationToken) * movement.Quantity
                    : null
            );
        }
        else if (basis.Carried is { } carried)
        {
            // Restamp, not Stamp: a copied seal is applied verbatim, nulls included. Stamp's fallback
            // to what was paid is right for a figure being worked out now and wrong for one being
            // copied — see VaultMovement.Restamp.
            movement.Restamp(carried);
        }
        else
        {
            movement.Stamp(await SealAsync(movement, basis.StandardAmount, cancellationToken));
        }

        // Nothing enters this drawer uncosted.
        //
        // One arrival the drawer cannot cost makes CarryingUnitCost refuse for that valuable forever:
        // every later payout books no profit, the position screen prints a dash, and nothing rewrites a
        // movement after the fact. The damage is permanent and out of all proportion to the input.
        //
        // So the rule lives here rather than at the six call sites - one place, and a seventh writer
        // inherits it without anyone deciding to. The commonest cause is a rate the feed could not
        // supply inside its freshness window; refusing the movement turns a bad minute at the counter
        // into a bad minute, instead of a cost basis that can never answer again. How tolerant that is
        // belongs to MaxRateAgeMinutes, not to a figure invented here.
        //
        // And nothing leaves it unpriced either. Departures used to be exempt on the reasoning that
        // they relieve at an average already in has and so need no rate - true of what the drawer GAVE
        // UP, and silent about what the movement FETCHED. Written in the feed's silence such a row
        // keeps its cost and loses its value, so its own gain goes unanswered forever: the rate it
        // happened at is the one figure here that nothing can work out again afterwards. Every counter
        // dialog already refuses to send one (cash prices itself in either direction); this is that
        // same rule said where a caller cannot go round it.
        //
        // A transfer is exempt because VaultPositionMath skips it - it moves metal between the shop's
        // own places and changes no cost. A carried seal is exempt because reversing an unstamped
        // movement leaves the reversal unstamped, and refusing that would make a legacy fis impossible
        // to cancel. A valuable that carries no ValuationCurrency at all - a non-cash departure - asks
        // no rate question in the first place.
        //
        // AND A COUNT IS EXEMPT, which it was not, and the refusal had no cure behind it. A count
        // neither bought nor sold: a surplus enters at the average the drawer already holds, and where
        // the shop holds none of that valuable there IS no average - CarryingUnitCost answers null,
        // Adjust records null, and a jeweler who found two ceyrek in a drawer the books say is empty
        // could not close the sheet at all. The 409 named nothing on it, and the documented cure was
        // unreachable in both directions: ResetVaultCostBasis refuses a cost while nothing is held,
        // and declaring zero leaves the average null all the same. Entering it at zero instead is the
        // one door this model exists to close - found metal would book as pure profit the moment it
        // left - so the honest outcome is the position saying it does not know. The count writes, the
        // valuable is marked unsealed, the screen says so, and ResetVaultCostBasis is now reachable
        // because the drawer holds something to cost. See VaultMovement.Adjust.
        //
        // THE EXEMPTION IS ON SourceKind, NOT ON THE TWO MOVEMENT TYPES, and the two spellings are not
        // equivalent: a transfer has three legs and only two of them are called TransferIn/TransferOut.
        // A refused or cancelled transfer returns to the source spelled Reversal - crediting the source
        // with RECEIVING value it had itself sent would inflate the day's incoming metal by twice the
        // transfer - and that leg carries no Amount, so Stamp writes nothing and it arrived here with a
        // positive quantity and no cost. On a coin or a scrap line it was refused outright:
        // ArrivalNotCosted, on the cancel button, with nothing on screen to fix. Cash escaped only by
        // accident, through the self-pricing in VaultMovement.Create. VaultPositionMath.Apply already
        // skipped on SourceKind for exactly this reason - "what makes a transfer neutral is that it is
        // a transfer" - and this guard had been left one spelling behind it.
        if (
            basis.Carried is null
            && movement.SourceKind is not VaultSourceKind.VaultTransfer
            && movement.MovementType is not VaultMovementType.CountAdjustment
        )
        {
            if (movement.Quantity > 0m && movement.CostBasisPureGold is null)
                return Result.Failure(VaultErrors.ArrivalNotCosted);

            if (movement.Quantity < 0m && movement.ValuationCurrency is not null && movement.PureGoldValue is null)
                return Result.Failure(VaultErrors.DepartureNotPriced);
        }

        var balance =
            context.VaultBalances.Local.FirstOrDefault(b => b.VaultId == movement.VaultId && b.Asset == asset)
            ?? await context.VaultBalances.FirstOrDefaultAsync(
                b =>
                    b.VaultId == movement.VaultId
                    && b.Kind == asset.Kind
                    && b.Currency == asset.Currency
                    && b.Purity == asset.Purity
                    && b.GoldCoinId == asset.GoldCoinId,
                cancellationToken
            );

        if (balance is null)
        {
            balance = VaultBalance.Open(movement.VaultId, asset);
            context.VaultBalances.Add(balance);
        }

        if (!balance.TryApply(movement))
            return Result.Failure(VaultErrors.InsufficientQuantity);

        // The shop's cost, advanced by the very function the replay folds — see
        // VaultPositionMath.Apply. A transfer falls through it untouched, and that decision lives
        // there rather than here so the drawer and the rebuild cannot disagree about what counts.
        // After TryApply, never before: a movement the drawer refuses must leave no trace.
        //
        // Asked afresh every time, and cheap: VaultPositions.ForAsync reads ChangeTracker.Local first,
        // so a second line on the same valuable gets the row this unit of work has already advanced
        // rather than a duplicate. A dictionary here would be a second cache of the same rows that
        // ExecuteInTransactionAsync's ChangeTracker.Clear cannot reach — on a replayed attempt it
        // handed back detached entities, and position.Set on a detached row writes nothing at all.
        var position = await VaultPositions.ForAsync(context, asset, cancellationToken);
        var step = VaultPositionMath.Apply(position.Snapshot, movement.ToPositionEntry());
        position.Set(step.Position);

        // Only the outgoing half learns anything here: what it was relieved at, and so what it earned.
        // A carried seal already holds both — it is undoing a movement that worked them out — and
        // recomputing would round a second time and leave a milligram behind per voided fiş.
        if (movement.Quantity < 0m && basis.Carried is null)
            movement.Relieve(step.Relieved);

        context.VaultMovements.Add(movement);
        return Result.Success();
    }

    /// <summary>
    /// Today's seal: the has gram rate, where it came from, and what the movement cost in fine gold.
    /// </summary>
    /// <remarks>
    /// <para>The rate comes from <see cref="PureGoldRates"/> — the same place the fiş reads, so a fiş
    /// and the drawer movements it writes cannot carry different figures.</para>
    ///
    /// <para>No rate still means no seal at all: a movement priced in sterling gets none, because the
    /// pricing engine carries no pair for it and a rate invented for the occasion would be worse than
    /// the gap it filled.</para>
    /// </remarks>
    private async Task<MovementSeal> SealAsync(
        VaultMovement movement,
        decimal? standardAmount,
        CancellationToken cancellationToken
    )
    {
        if (movement.ValuationCurrency?.ToDisplayCurrency() is not { } currency)
            return default;

        if (await rates.ForAsync(currency, cancellationToken) is not { } resolved)
            return default;

        return new MovementSeal(
            resolved.Price,
            standardAmount is { } standard ? VaultMovement.InPureGold(standard, resolved.Price) : null,
            RateSource: resolved.Source
        );
    }
}
