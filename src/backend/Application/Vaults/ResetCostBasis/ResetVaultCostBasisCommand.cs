using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.ResetCostBasis;

/// <summary>
/// Declares what one valuable is held at from now on, and books the difference as earned.
/// </summary>
/// <remarks>
/// <para><b>The opening balance and a period close are the same act</b>, so they are the same command:
/// both say "as of now I hold this much, at this cost, and everything before it is settled".</para>
///
/// <para><b>The difference is never absorbed.</b> Raising the basis says the shop has banked that much
/// of its unrealised gain; lowering it books a loss. Without booking it, a jeweler could erase a good
/// month by typing a bigger number or manufacture one by typing a smaller, and no report downstream
/// would disagree. That is why <see cref="PureGoldCost"/> is the only figure the caller sends: the
/// quantity comes from the drawers and the difference is computed here.</para>
///
/// <para><b>In has, because the domain keeps one scale.</b> The screen types ₺ per gram and converts
/// before it asks, showing the jeweler the has figure it is about to record — the same rule
/// <c>SaleProfit</c> follows, and what keeps a shop holding dollars comparable to one holding scrap.</para>
/// </remarks>
/// <param name="PureGoldCost">
/// What the whole holding is to be carried at, in grams of fine gold. Zero is meaningful: it settles a
/// valuable the shop has stopped carrying.
/// </param>
public sealed record ResetVaultCostBasisCommand(
    ValuableKind Kind,
    SettlementUnit? Currency,
    Karat? Purity,
    int? GoldCoinId,
    decimal PureGoldCost,
    string Reason
) : ICommand<VaultCostResetDto>, ITenantScoped, ICacheInvalidating
{
    /// <summary>The valuable being re-based. Computed from the four columns, as everywhere else.</summary>
    /// <remarks>
    /// <b>Internal, so it stays off the JSON and OpenAPI surface.</b> Public, it is emitted as a
    /// required <c>asset</c> field on the generated client and the caller has to send the shop's own
    /// derivation back to it — the same reason <c>RecordVaultMovementCommand.Asset</c> is internal.
    /// </remarks>
    internal ValuableRef Asset => ValuableRef.From(Kind, Currency, Purity, GoldCoinId);

    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.VaultPosition];
}

/// <summary>What the reset recorded, so the screen can state it rather than recompute it.</summary>
/// <param name="RealizedPureGold">
/// Signed. Positive means the shop banked unrealised gain; negative books a loss.
/// </param>
public sealed record VaultCostResetDto(
    decimal Quantity,
    decimal PreviousPureGoldCost,
    decimal PureGoldCost,
    decimal RealizedPureGold
);

internal sealed class ResetVaultCostBasisCommandHandler(
    IApplicationDbContext context,
    VaultPositionReader reader,
    TimeProvider timeProvider
) : ICommandHandler<ResetVaultCostBasisCommand, VaultCostResetDto>
{
    public Task<Result<VaultCostResetDto>> Handle(
        ResetVaultCostBasisCommand request,
        CancellationToken cancellationToken
    ) => context.ExecuteInTransactionAsync(ct => DeclareAsync(request, ct), cancellationToken);

    /// <summary>
    /// Reads where the valuable stands and writes the anchor that settles it.
    /// </summary>
    /// <remarks>
    /// <b>One transaction, because the two halves have to describe the same instant.</b> The quantity
    /// comes from the drawers and the cutoff from the ledger's newest row, and a fiş completing
    /// between those two reads would land in neither: not in the snapshot, and not after the cutoff
    /// either. The row would then disagree with the drawers for good, since the table is append-only.
    /// </remarks>
    private async Task<Result<VaultCostResetDto>> DeclareAsync(
        ResetVaultCostBasisCommand request,
        CancellationToken cancellationToken
    )
    {
        var positions = await reader.ReadAsync(cancellationToken);
        var current = positions.FirstOrDefault(p => p.Asset == request.Asset);

        // Read after the position, so nothing the replay saw sits beyond the cutoff. Across every
        // drawer, like the position itself: a cost belongs to the shop, not to one çekmece.
        var settledThrough = await context.VaultMovements.MaxAsync(m => (int?)m.Id, cancellationToken) ?? 0;

        var quantity = current?.LedgerQuantity ?? 0m;
        var previous = Round(current?.Held.PureGoldCost ?? 0m);

        // Cost without something to hold it against is a number attached to nothing: the next movement
        // in would inherit it as if the metal had been there all along. Settling an emptied valuable at
        // zero is the one thing this shape allows, and it is exactly right.
        if (quantity <= 0m && request.PureGoldCost > 0m)
            return Result.Failure<VaultCostResetDto>(VaultErrors.NothingHeldToCost);

        // Null, not zero, when nothing has ever been declared: an opening balance settles nothing, and
        // VaultCostBasis.Declare is where that rule lives. Passing the replayed cost as a bare decimal
        // would make a shop's opening stock read as profit earned on day one.
        var before = current?.Anchor is null ? (decimal?)null : previous;

        var anchor = VaultCostBasis.Declare(
            request.Asset,
            timeProvider.GetUtcNow(),
            settledThrough,
            quantity,
            Round(request.PureGoldCost),
            before,
            request.Reason
        );

        context.VaultCostBases.Add(anchor);

        // An anchor is not an audit row, and this is the line that makes the summary above true.
        // Nothing else moves the live position to a declaration: VaultPosting advances it one
        // movement at a time and never reads an anchor, and VaultPositionSeeder folds one only for
        // a tenant that has no rows at all. Without this the command wrote history and changed
        // nothing a jeweler could see -- the dash stayed on the position screen, CarryingUnitCost
        // went on refusing to answer, and every later payout of that valuable booked no profit,
        // which is the exact state this command is the screen's documented cure for.
        //
        // Inside the transaction the anchor was measured in, so the quantity it settles and the
        // quantity the position carries are read from the same instant.
        var position = await VaultPositions.ForAsync(context, request.Asset, cancellationToken);
        position.Set(anchor.Settles);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A fiş advanced this valuable's position between the read above and this write. Retry,
            // do not merge: the quantity the anchor settles was measured before that movement, so
            // committing would anchor the shop's basis to a holding it no longer has -- and the
            // anchor is append-only, so the disagreement would outlive the race that caused it.
            return Result.Failure<VaultCostResetDto>(VaultErrors.BalanceChanged);
        }

        return Result.Success(
            new VaultCostResetDto(quantity, previous, anchor.PureGoldCost, anchor.RealizedPureGold)
        );
    }

    /// <summary>
    /// Six decimals, matching the column. <b>Not the three a fine gram is printed at:</b> the cost
    /// arrives divided out of a money figure, and rounding it here is what turned a declared rate of
    /// 7.000 into 6.999,92 when it was read back. What is displayed is rounded by the pipe that
    /// displays it.
    /// </summary>
    private static decimal Round(decimal value) => Math.Round(value, 6, MidpointRounding.AwayFromZero);
}
