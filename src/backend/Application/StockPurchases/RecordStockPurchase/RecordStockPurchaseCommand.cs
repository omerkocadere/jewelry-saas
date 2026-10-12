using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.StockPurchases.RecordStockPurchase;

/// <summary>
/// Records goods bought by weight from a workshop or a wholesaler: the grams go into a drawer as
/// unbarcoded jewellery, and the supplier's account is debited with what was agreed for them.
/// </summary>
/// <param name="CounterpartyId">The supplier's card. A wholesaler or a workshop — never a customer's.</param>
/// <param name="VaultId">The drawer the goods are put in.</param>
/// <param name="Lines">A weight at a hallmark, and the labour it was bought at — one line per rate.</param>
/// <param name="OccurredAt">
/// When the goods were taken over. Defaults to now — a delivery entered the next morning needs
/// yesterday's date, or the supplier's statement is a day out for the rest of its life.
/// </param>
/// <remarks>
/// <para><b>No rate, and no lock.</b> The metal is owed in has, which is a weight times a fineness;
/// labour quoted in milyem is has too, and labour quoted in money is owed in that money. Nothing is
/// converted, so there is no price to ask the market for.</para>
///
/// <para><b>Nothing cached moves.</b> A drawer, an account and the Assets screen are read live, and the
/// stock report counts barcoded pieces, which a purchase does not create.</para>
/// </remarks>
public sealed record RecordStockPurchaseCommand(
    int CounterpartyId,
    int VaultId,
    IReadOnlyList<StockPurchaseLineInput> Lines,
    DateTimeOffset? OccurredAt,
    string? Notes
) : ICommand<int>, ITenantScoped;

/// <summary>One line as it is typed: a weight at a hallmark, bought at one labour rate.</summary>
/// <param name="LabourRate">
/// Labour for one gram, in <paramref name="LabourUnit"/>. Milyem travels as a fraction — 40 milyem is
/// 0.040 — the way a product's işçilik does. Zero for goods bought without labour.
/// </param>
/// <param name="LabourUnit">
/// <see cref="SettlementUnit.PureGoldGram"/> for labour quoted in milyem; TRY, USD or EUR for labour
/// quoted in money per gram.
/// </param>
/// <param name="PieceCount">How many pieces the weight is made of, when anyone counted.</param>
public sealed record StockPurchaseLineInput(
    Karat Purity,
    decimal Grams,
    decimal LabourRate,
    SettlementUnit LabourUnit,
    int? PieceCount,
    string? Description
);

internal sealed class RecordStockPurchaseCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    VaultPosting vaultPosting,
    TimeProvider timeProvider,
    IComplianceScreening screening
) : ICommandHandler<RecordStockPurchaseCommand, int>
{
    public async Task<Result<int>> Handle(RecordStockPurchaseCommand request, CancellationToken cancellationToken)
    {
        // The endpoint admits the stock officer, and the tenant filter does not narrow to a store or a
        // drawer: this is what keeps an officer to the drawers they work.
        var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, request.VaultId, cancellationToken);
        if (vaultResult.IsFailure)
            return Result.Failure<int>(vaultResult.Error);

        // A bank account has no store and holds nothing but its own money. Asked here so the answer
        // names the mistake; VaultPosting would refuse the first line all the same.
        if (vaultResult.Value is not { Kind: VaultKind.Drawer, StoreId: { } storeId })
            return Result.Failure<int>(StockPurchaseErrors.VaultNotADrawer);

        var role = await context
            .Counterparties.AsNoTracking()
            .Where(c => c.Id == request.CounterpartyId)
            .Select(c => (CounterpartyRole?)c.Role)
            .FirstOrDefaultAsync(cancellationToken);

        if (role is null)
            return Result.Failure<int>(CounterpartyErrors.NotFound(request.CounterpartyId));

        // See StockPurchaseErrors.NotASupplier: a customer's card is read at the counter, and what
        // this posts would say what the goods cost.
        if (!role.Value.IsSupplier())
            return Result.Failure<int>(StockPurchaseErrors.NotASupplier);

        // Goods taken from a listed supplier are a transaction with them (6415 md. 13/1): held for the owner like a fiş.
        // Out here, not in WriteAsync — the screening may ask MASAK, and the transaction below is replayed.
        var verdict = await screening.ScreenAsync(
            currentUser.TenantId!.Value,
            request.CounterpartyId,
            ScreeningTrigger.StockPurchase,
            cancellationToken
        );
        if (verdict.Held)
            return Result.Failure<int>(ComplianceErrors.ApprovalRequired);

        return await context.ExecuteInTransactionAsync(ct => WriteAsync(request, storeId, ct), cancellationToken);
    }

    /// <remarks>
    /// <b>Everything written is loaded in here, not before.</b> <c>ExecuteInTransactionAsync</c> clears
    /// the change tracker before each attempt, so a row read outside it is detached by the time this
    /// runs, and a mutation of a detached row writes nothing at all.
    /// </remarks>
    private async Task<Result<int>> WriteAsync(
        RecordStockPurchaseCommand request,
        int storeId,
        CancellationToken cancellationToken
    )
    {
        var account = await context
            .CurrentAccounts.Include(a => a.Balances)
            .FirstOrDefaultAsync(a => a.CounterpartyId == request.CounterpartyId, cancellationToken);

        if (account is null)
            return Result.Failure<int>(CurrentAccountErrors.NotFound(request.CounterpartyId));

        if (!account.IsActive)
            return Result.Failure<int>(CurrentAccountErrors.Inactive);

        var occurredAt = request.OccurredAt ?? timeProvider.GetUtcNow();

        var purchase = StockPurchase.Record(
            storeId,
            request.VaultId,
            request.CounterpartyId,
            [
                .. request.Lines.Select(line =>
                    StockPurchaseLine.Create(
                        line.Purity,
                        line.Grams,
                        line.LabourRate,
                        line.LabourUnit,
                        line.PieceCount,
                        line.Description.TrimToNull()
                    )
                ),
            ],
            // Snapshotted, not joined: the document has to keep reading correctly after the user who
            // recorded it leaves and their row is soft-deleted.
            new StockPurchaseContext(occurredAt, currentUser.UserId, currentUser.FullName),
            request.Notes.TrimToNull()
        );

        // Saved first so it has an id: the drawer's transaction and the ledger entries point back at
        // it, and one naming source 0 is a line no cancellation can ever find.
        context.StockPurchases.Add(purchase);
        await context.SaveChangesAsync(cancellationToken);

        var posted = await PutInDrawerAsync(purchase, cancellationToken);
        if (posted.IsFailure)
            return Result.Failure<int>(posted.Error);

        await DebitSupplierAsync(purchase, account, cancellationToken);

        try
        {
            // One SaveChanges for the goods and the debt: a drawer holding grams nobody is owed for, or
            // an account owing for grams no drawer holds, is exactly what this document exists to
            // prevent.
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone moved this drawer or posted to this account at once and this one lost the race.
            // Retry, do not merge — the quantities this handler read are stale.
            return Result.Failure<int>(VaultErrors.BalanceChanged);
        }

        return Result.Success(purchase.Id);
    }

    /// <summary>Puts every line's grams into the drawer, as one transaction of the purchase.</summary>
    /// <remarks>
    /// A line each, not one per hallmark: two lines of 14 ayar bought at different labour are two rows
    /// of the delivery, and the drawer's history reads like the document that wrote it. Their sum is
    /// what the balance shows.
    /// </remarks>
    private async Task<Result> PutInDrawerAsync(StockPurchase purchase, CancellationToken cancellationToken)
    {
        var transaction = await vaultPosting.EnsureTransactionAsync(
            purchase.VaultId,
            VaultSourceKind.StockPurchase,
            purchase.Id,
            purchase.OccurredAt,
            cancellationToken
        );

        // Each movement carries its own line's note — "bilezik" — and nothing where none was typed:
        // the purchase's number already heads the block these movements are read in.
        var movementContext = new VaultMovementContext(purchase.OccurredAt, currentUser.UserId, currentUser.FullName);

        await vaultPosting.LoadBalancesAsync([purchase.VaultId], cancellationToken);

        return await vaultPosting.ApplyAllAsync(
            purchase.Lines.Select(line =>
                VaultMovement.Create(
                    transaction,
                    line.Asset,
                    line.Grams,
                    VaultMovementType.StockPurchase,
                    movementContext with
                    {
                        Description = line.Description,
                    }
                )
            ),
            cancellationToken
        );
    }

    /// <summary>Debits the supplier's account with what the goods owe, one entry per register.</summary>
    /// <remarks>
    /// A <see cref="CurrentAccountEntryType.Purchase"/> — the shop took goods in and has not paid for
    /// them — so the sign is the type's and the amounts stay positive magnitudes. Goods bought at three
    /// dollars a gram write two entries, has and dollars, because they are two debts: the ledger never
    /// nets across units, and converting one into the other here would need a rate nobody agreed.
    /// </remarks>
    private async Task DebitSupplierAsync(
        StockPurchase purchase,
        CurrentAccount account,
        CancellationToken cancellationToken
    )
    {
        foreach (var debt in purchase.Debts())
        {
            var entry = CurrentAccountEntry.Create(
                account.Id,
                debt.Unit,
                debt.Amount,
                CurrentAccountEntryType.Purchase,
                new CurrentAccountEntryContext(
                    purchase.OccurredAt,
                    currentUser.UserId,
                    currentUser.FullName,
                    CurrentAccountSourceKind.StockPurchase,
                    purchase.Id,
                    purchase.VaultId,
                    purchase.Number
                )
            );

            await LedgerPosting.ApplyAsync(context, entry, cancellationToken);
        }
    }
}
