using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.GetVaultMovements;

/// <summary>
/// One drawer's history, newest first — and, for a single valuable, what the drawer held after each row.
/// </summary>
/// <remarks>
/// <para>The screen exists to answer one question a jeweler asks out loud: <i>"kasada ₺32.000 var
/// diyorsun da, neden 32.000 var?"</i> Every movement behind that figure was already recorded and the
/// list simply never added them up. See <c>RunningBalance</c> for the arithmetic and
/// <c>VaultMovementDto.BalanceAfter</c> for when it may be shown at all.</para>
/// </remarks>
public sealed record GetVaultMovementsQuery : QueryParamsBase, IQuery<PaginatedList<VaultMovementDto>>, ITenantScoped
{
    public int VaultId { get; init; }

    /// <summary>
    /// Left null the list shows everything, which is how a drawer is normally read. Nullable because
    /// minimal-API binding makes a non-nullable value type on an <c>[AsParameters]</c> record
    /// <i>required</i> — the request is rejected with 400 before any initialiser runs.
    /// </summary>
    /// <remarks>
    /// Setting it <b>withholds the running balance</b>: a type filter punches holes in the order, and
    /// the movements it hides moved the drawer all the same. See <see cref="VaultMovementDto.BalanceAfter"/>.
    /// </remarks>
    public VaultMovementType? MovementType { get; init; }

    public DateTimeOffset? From { get; init; }

    public DateTimeOffset? To { get; init; }

    // ── Which valuable, as its four columns ──────────────────────────────────
    /// <summary>The valuable's kind; the three below it are its discriminators.</summary>
    /// <remarks>
    /// <para><b>The four columns, never an <c>AssetKey</c> string.</b> The key is a switch over these
    /// four, computed after materialisation (see the handler) — filtering on it in SQL would mean a
    /// CASE chain nobody keeps in step with <see cref="ValuableRef"/>, or a second parser of a format
    /// the domain owns. The client sends back what <c>GetVaultAssetsQuery</c> handed it and never
    /// spells a key itself.</para>
    ///
    /// <para><b>Three of the four are always null, and that is not fragile.</b>
    /// <see cref="ValuableRef.IsValid"/> guarantees exactly one discriminator per valuable, so every
    /// cash row has a null purity and every scrap row a null currency — the skipped <c>WhereIf</c>s
    /// constrain nothing that needed constraining.</para>
    /// </remarks>
    public ValuableKind? AssetKind { get; init; }

    public SettlementUnit? AssetCurrency { get; init; }

    public Karat? AssetPurity { get; init; }

    public int? AssetGoldCoinId { get; init; }

    /// <summary>The four columns as one thing, or <c>null</c> when the list is unfiltered by valuable.</summary>
    internal ValuableRef? Asset() =>
        AssetKind is { } kind ? ValuableRef.From(kind, AssetCurrency, AssetPurity, AssetGoldCoinId) : null;
}

internal sealed class GetVaultMovementsQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetVaultMovementsQuery, PaginatedList<VaultMovementDto>>
{
    public async Task<Result<PaginatedList<VaultMovementDto>>> Handle(
        GetVaultMovementsQuery request,
        CancellationToken cancellationToken
    )
    {
        var readable = await VaultAccess.EnsureReadableAsync(context, currentUser, request.VaultId, cancellationToken);

        if (readable.IsFailure)
            return Result.Failure<PaginatedList<VaultMovementDto>>(readable.Error);

        var toExclusive = request.To?.EndOfDayExclusive();
        var asset = request.Asset();

        // Cost and the gain on it are the shop’s margin seen from the other end, withheld from a
        // seller the way ProfitMargin is. PureGoldValue stays: it is the line’s own amount at the
        // rate it moved, and the amount is already on the row. Hiding one of the pair is what makes
        // the redaction real — value minus cost is the gain, so leaving both would state it.
        var mayReadCost = currentUser.IsAnyAdmin;

        // The sort is hard-coded and is now a correctness constraint rather than a default: the
        // running balance walks this exact order, and `Id` is what breaks the tie between two
        // movements that share a second — which every multi-line fiş produces.
        var page = await context
            .VaultMovements.AsNoTracking()
            .Where(m => m.VaultId == request.VaultId)
            .WhereIf(request.MovementType, m => m.MovementType == request.MovementType!.Value)
            .WhereIf(request.From, m => m.OccurredAt >= request.From!.Value)
            .WhereIf(toExclusive, m => m.OccurredAt < toExclusive!.Value)
            .WhereIf(asset is not null, ValuableFilters.Movement(asset))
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
                m.ActorFullName,
                BalanceAfter: null,
                CostBasisPureGold: mayReadCost ? m.CostBasisPureGold : null,
                PureGoldValue: m.PureGoldValue,
                RealizedProfitPureGold: mayReadCost ? m.RealizedProfitPureGold : null,
                Link: null
            ))
            .PageByAsync(request, cancellationToken);

        // AssetKey is a switch over the four columns — computable in SQL only as a CASE chain nobody
        // would keep in step with ValuableRef. Filled after materialisation, from the one implementation.
        var withKeys = page.Map(m =>
            m with
            {
                Asset = ValuableRefDto.From(
                    ValuableRef.From(m.Asset.Kind, m.Asset.Currency, m.Asset.Purity, m.Asset.GoldCoinId)
                ),
            }
        );

        var linked = await WithLinksAsync(withKeys, request.VaultId, cancellationToken);

        // Never under a type filter, and that rule is the server's to enforce: a screen must not be
        // able to ask for a figure that would be meaningless. A type filter is the one narrowing that
        // punches holes *inside* the page — the skipped rows moved the drawer between two visible ones
        // — so the walk down would be wrong rather than merely partial. A date range narrows to a
        // contiguous window and an asset filter to one ladder; both stay exact.
        return Result.Success(
            request.MovementType is not null
                ? linked
                : await WithRunningBalanceAsync(linked, request.VaultId, cancellationToken)
        );
    }

    /// <summary>Gives every row that came from a document somewhere to go.</summary>
    /// <remarks>
    /// <para>Three lookups, each skipped when the page holds none of that kind — a drawer's history is
    /// usually all sales, so the usual page costs one.</para>
    ///
    /// <para><b>A collection's link is not its source id.</b> The movement's source is a
    /// <c>CurrentAccountEntry</c>; what is worth opening is the customer's statement, whose id lives
    /// two joins away. Carrying one field for both is how a row ends up pointing at
    /// <c>/customers/418/statement</c> with a ledger-entry id in it.</para>
    ///
    /// <para><b>Counts and hand-typed rows get nothing.</b> "Sayım Farkı" already says it came from a
    /// count and "Masraf" already says somebody typed it; a chip repeating that beside the label is
    /// the stutter <c>signedQuantity</c> records on the screen itself.</para>
    /// </remarks>
    private async Task<PaginatedList<VaultMovementDto>> WithLinksAsync(
        PaginatedList<VaultMovementDto> page,
        int vaultId,
        CancellationToken cancellationToken
    )
    {
        var saleIds = SourceIds(page, VaultSourceKind.SaleDocument);
        var transferIds = SourceIds(page, VaultSourceKind.VaultTransfer);
        var entryIds = SourceIds(page, VaultSourceKind.CurrentAccountEntry);

        // The fiş number, because that is what is printed on the paper in the customer's hand.
        var sales =
            saleIds.Count == 0
                ? []
                : await context
                    .SaleDocuments.AsNoTracking()
                    .Where(d => saleIds.Contains(d.Id))
                    // Projected, not materialised: ToDictionaryAsync's selectors are Func rather than
                    // Expression, so without this Select the whole SaleDocument row — every profit
                    // column, Notes, RowVersion — comes off the wire to read one string, on every page
                    // of the drawer's history.
                    .Select(d => new { d.Id, d.DocumentNo })
                    .ToDictionaryAsync(d => d.Id, d => d.DocumentNo, cancellationToken);

        // The drawer at the other end, named from this drawer's point of view. A transfer has no
        // number a jeweler ever says out loud, and "Depo" answers where it went in one word.
        var transfers =
            transferIds.Count == 0
                ? []
                : await context
                    .VaultTransfers.AsNoTracking()
                    .Where(t => transferIds.Contains(t.Id))
                    .Select(t => new
                    {
                        t.Id,
                        Counterpart = t.SourceVaultId == vaultId ? t.TargetVault!.Name : t.SourceVault!.Name,
                    })
                    .ToDictionaryAsync(x => x.Id, x => x.Counterpart, cancellationToken);

        // An explicit two-step join: CurrentAccountEntry carries no navigation to its account, and the
        // id this produces is the CUSTOMER's — see the remark above.
        var collections =
            entryIds.Count == 0
                ? []
                : await (
                    from entry in context.CurrentAccountEntries.AsNoTracking()
                    join account in context.CurrentAccounts.AsNoTracking()
                        on entry.CurrentAccountId equals account.Id
                    join customer in context.Customers.AsNoTracking() on account.CustomerId equals customer.Id
                    where entryIds.Contains(entry.Id)
                    select new
                    {
                        EntryId = entry.Id,
                        account.CustomerId,
                        customer.FullName,
                    }
                ).ToDictionaryAsync(x => x.EntryId, x => (x.CustomerId, x.FullName), cancellationToken);

        return page.Map(m => m with { Link = LinkFor(m, sales, transfers, collections) });
    }

    private static VaultMovementLinkDto? LinkFor(
        VaultMovementDto movement,
        IReadOnlyDictionary<int, string> sales,
        IReadOnlyDictionary<int, string> transfers,
        IReadOnlyDictionary<int, (int CustomerId, string FullName)> collections
    )
    {
        if (movement.SourceId is not { } sourceId)
            return null;

        return movement.SourceKind switch
        {
            VaultSourceKind.SaleDocument when sales.TryGetValue(sourceId, out var documentNo) => new(
                VaultMovementLinkTarget.SaleDocument,
                sourceId,
                documentNo
            ),
            VaultSourceKind.VaultTransfer when transfers.TryGetValue(sourceId, out var counterpart) => new(
                VaultMovementLinkTarget.VaultTransfer,
                sourceId,
                counterpart
            ),
            VaultSourceKind.CurrentAccountEntry when collections.TryGetValue(sourceId, out var customer) => new(
                VaultMovementLinkTarget.CustomerStatement,
                customer.CustomerId,
                customer.FullName
            ),
            // Manual and VaultCount by design; a source whose row has since been deleted by accident —
            // the label is what the link is for, and inventing one would send the reader nowhere.
            _ => null,
        };
    }

    private static List<int> SourceIds(PaginatedList<VaultMovementDto> page, VaultSourceKind kind) =>
        [.. page.Items.Where(m => m.SourceKind == kind && m.SourceId != null).Select(m => m.SourceId!.Value).Distinct()];

    /// <summary>Fills the "kalan" column by counting back from what the drawer holds now.</summary>
    /// <remarks>
    /// <para>Two grouped reads and a pure walk, whatever the page holds. "Newer" is spelled as the
    /// same total order the page is sorted by — comparing <c>OccurredAt</c> alone would drop one leg of
    /// every multi-line fiş — and it is absolute over the whole ledger rather than over the page or the
    /// filter, which is what keeps the column exact on page nine and under a date range alike.</para>
    ///
    /// <para><b>One anchor answers for every valuable.</b> The page is a contiguous slice of one global
    /// order, so between its first row and the first row of any one valuable there is only page content
    /// — which holds no newer row of that valuable, by definition of being its first. The single grouped
    /// sum below therefore serves them all, rather than a query per valuable on the page.</para>
    /// </remarks>
    private async Task<PaginatedList<VaultMovementDto>> WithRunningBalanceAsync(
        PaginatedList<VaultMovementDto> page,
        int vaultId,
        CancellationToken cancellationToken
    )
    {
        if (page.Items.Count == 0)
            return page;

        // `Items` is a collection, not a list: the walk needs position, and the page is at most the
        // 50 rows `QueryParamsBase` caps a request at.
        var rows = page.Items.ToList();

        var heldNow = await context
            .VaultBalances.AsNoTracking()
            .Where(b => b.VaultId == vaultId)
            .Select(b => new
            {
                b.Kind,
                b.Currency,
                b.Purity,
                b.GoldCoinId,
                b.Quantity,
            })
            .ToListAsync(cancellationToken);

        var first = rows[0];

        var newer = await context
            .VaultMovements.AsNoTracking()
            .Where(m => m.VaultId == vaultId)
            .Where(m => m.OccurredAt > first.OccurredAt || (m.OccurredAt == first.OccurredAt && m.Id > first.Id))
            .GroupBy(m => new
            {
                m.Kind,
                m.Currency,
                m.Purity,
                m.GoldCoinId,
            })
            .Select(g => new
            {
                g.Key.Kind,
                g.Key.Currency,
                g.Key.Purity,
                g.Key.GoldCoinId,
                Quantity = g.Sum(m => m.Quantity),
            })
            .ToListAsync(cancellationToken);

        var balances = RunningBalance.Of(
            [.. rows.Select(m => new RunningBalance.Row<ValuableRef>(KeyOf(m.Asset), m.Quantity))],
            heldNow.ToDictionary(
                b => ValuableRef.From(b.Kind, b.Currency, b.Purity, b.GoldCoinId),
                b => b.Quantity
            ),
            newer.ToDictionary(
                g => ValuableRef.From(g.Kind, g.Currency, g.Purity, g.GoldCoinId),
                g => g.Quantity
            )
        );

        return new PaginatedList<VaultMovementDto>(
            [.. rows.Select((m, i) => m with { BalanceAfter = balances[i] })],
            page.TotalCount,
            page.PageNumber,
            page.PageSize
        );
    }

    /// <summary>The four columns as the one value both dictionaries are keyed by.</summary>
    private static ValuableRef KeyOf(ValuableRefDto asset) =>
        ValuableRef.From(asset.Kind, asset.Currency, asset.Purity, asset.GoldCoinId);
}
