using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Sales.CancelSale;

/// <summary>
/// Reverses a fiş: every movement it wrote gets an opposite, and nothing is deleted.
/// </summary>
/// <remarks>
/// <para><b>Reversal, not deletion.</b> A deleted document leaves the drawer holding metal that
/// nothing explains and the morning count with nothing to point at. The original movements stay
/// exactly where they are, so the drawer can still be reconstructed for the moment before.</para>
///
/// <para>The reversals are derived from the drawer's own history rather than recomputed from the
/// document's lines: a line tells you what was agreed, a movement tells you what actually moved, and
/// after a cancellation only the second one has to come back out.</para>
/// </remarks>
public sealed record CancelSaleDocumentCommand(int Id, string? Reason) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.SalesReport, CacheTags.TenantReport, CacheTags.ProfitReport, CacheTags.VaultPosition];
}

internal sealed class CancelSaleDocumentCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    VaultPosting vaultPosting,
    TimeProvider timeProvider
) : ICommandHandler<CancelSaleDocumentCommand>
{
    public async Task<Result> Handle(CancelSaleDocumentCommand request, CancellationToken cancellationToken)
    {
        var document = await context
            .SaleDocuments.Include(d => d.Items)
            .FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken);

        if (document is null)
            return Result.Failure(SaleErrors.NotFound(request.Id));

        if (document.Status == SaleDocumentStatus.Cancelled)
            return Result.Failure(SaleErrors.AlreadyCancelled);

        // The same rule that governed writing it: only someone who may write to that drawer may take
        // its contents back out.
        var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, document.VaultId, cancellationToken);
        if (vaultResult.IsFailure)
            return Result.Failure(vaultResult.Error);

        return await context.ExecuteInTransactionAsync(ct => ReverseAsync(request, document.Id, ct), cancellationToken);
    }

    private async Task<Result> ReverseAsync(CancelSaleDocumentCommand request, int documentId, CancellationToken ct)
    {
        // Re-read inside the transaction: ExecuteInTransactionAsync clears the change tracker before
        // each attempt, so anything loaded outside it is detached by the time we get here.
        var document = await context
            .SaleDocuments.Include(d => d.Items)
            .FirstAsync(d => d.Id == documentId, ct);

        var at = timeProvider.GetUtcNow();
        var reason = request.Reason?.Trim();

        if (!document.Cancel(at, currentUser.UserId, currentUser.FullName))
            return Result.Failure(SaleErrors.AlreadyCancelled);

        var reversalResult = await ReverseVaultMovementsAsync(document, at, reason, ct);
        if (reversalResult.IsFailure)
            return reversalResult;

        await ReverseLedgerEntriesAsync(document, at, reason, ct);
        await ReturnProductsToStockAsync(document, ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(SaleErrors.DocumentChanged);
        }

        return Result.Success();
    }

    private async Task<Result> ReverseVaultMovementsAsync(
        SaleDocument document,
        DateTimeOffset at,
        string? reason,
        CancellationToken ct
    )
    {
        var originals = await context
            .VaultMovements.Where(m =>
                m.SourceKind == VaultSourceKind.SaleDocument
                && m.SourceId == document.Id
                && m.MovementType != VaultMovementType.Reversal
            )
            .ToListAsync(ct);

        if (originals.Count == 0)
            return Result.Success();

        var movementContext = new VaultMovementContext(
            at,
            currentUser.UserId,
            currentUser.FullName,
            VaultSourceKind.SaleDocument,
            document.Id,
            Description: reason ?? document.DocumentNo
        );

        // The drawers' balances, tracked and in one query, so VaultPosting's Local lookup hits for
        // every reversal below. Left out, each distinct valuable on the fiş costs its own round trip
        // while the transaction holds write locks on a drawer the next seller is waiting on — the
        // same reason CompleteSaleDocumentCommand and VaultTransferPosting preload theirs, and the
        // same reason ReverseLedgerEntriesAsync preloads the balances it is about to move.
        //
        // Read off the movements rather than off document.VaultId: what has to come back out is
        // wherever it actually went, which is what these rows record.
        var vaultIds = originals.Select(m => m.VaultId).Distinct().ToList();
        await context.VaultBalances.Where(b => vaultIds.Contains(b.VaultId)).LoadAsync(ct);
        // The tenant's position rows go with them, and for the same reason: VaultPositions.ForAsync
        // reads Local first, so without this each distinct valuable costs a second seek of its own —
        // the one table the preloads had been leaving out. One row per valuable per tenant, so the
        // whole set is a few dozen rows.
        await context.VaultAssetPositions.LoadAsync(ct);


        foreach (var original in originals)
        {
            var reversal = VaultMovement.Create(
                original.VaultId,
                original.Asset,
                Math.Abs(original.Quantity),
                VaultMovementType.Reversal,
                movementContext with { UnitPrice = original.UnitPrice, Amount = original.Amount, Currency = original.ValuationCurrency },
                // Whichever way the original went, this goes the other.
                original.Quantity > 0 ? VaultDirection.Out : VaultDirection.In
            );

            // Sealed with the ORIGINAL movement's own figures, not today's. A reversal undoes a
            // position the shop took at a moment in the past; valuing it at today's rate would book an
            // exchange gain on a transaction that, once cancelled, never took a position at all — and
            // the drawer's cost basis would drift by the difference every time a fiş was voided.
            //
            // Carrying the seal also carries its ABSENCE: a rate passed as a bare nullable read as
            // "look one up", so reversing a movement written during a feed outage used to stamp the
            // reversal at today's rate and give the drawer a basis its other half never had.
            var posted = await vaultPosting.ApplyAsync(reversal, MovementBasis.CarriedFrom(original), ct);

            // The drawer has already spent what the fiş put into it. Cancelling would drive the
            // balance negative, which is metal that is not there — the shop has to settle it as its
            // own movement instead.
            if (posted.IsFailure)
                return posted;
        }

        return Result.Success();
    }

    private async Task ReverseLedgerEntriesAsync(
        SaleDocument document,
        DateTimeOffset at,
        string? reason,
        CancellationToken ct
    )
    {
        var originals = await context
            .CurrentAccountEntries.Where(e =>
                e.SourceKind == CurrentAccountSourceKind.SaleDocument
                && e.SourceId == document.Id
                && e.EntryType != CurrentAccountEntryType.Adjustment
            )
            .ToListAsync(ct);

        if (originals.Count == 0)
            return;

        var accountIds = originals.Select(e => e.CurrentAccountId).Distinct().ToList();

        // Loaded tracked and in one query, so the Local lookup inside LedgerPosting hits for every
        // reversal below. Left out, each one costs its own round trip while the transaction holds.
        await context.CurrentAccountBalances.Where(b => accountIds.Contains(b.CurrentAccountId)).LoadAsync(ct);

        foreach (var original in originals)
        {
            // Adjustment rather than a Sale of the opposite sign: on a statement this reads as a
            // correction, which is what it is, and the SourceId beside it says which fiş.
            var reversal = CurrentAccountEntry.Create(
                original.CurrentAccountId,
                original.Unit,
                Math.Abs(original.Amount),
                CurrentAccountEntryType.Adjustment,
                new CurrentAccountEntryContext(
                    at,
                    currentUser.UserId,
                    currentUser.FullName,
                    CurrentAccountSourceKind.SaleDocument,
                    document.Id,
                    original.VaultId,
                    reason ?? document.DocumentNo
                ),
                original.Amount > 0 ? LedgerDirection.Credit : LedgerDirection.Debit
            );

            await LedgerPosting.ApplyAsync(context, reversal, ct);
        }
    }

    /// <summary>
    /// Puts barcoded pieces back on the shelf and clears the sale metadata.
    /// </summary>
    /// <remarks>
    /// The counterpart of the <c>Product.Sold*</c> write on completion. Left out, the ring stays
    /// marked sold on a fiş that no longer exists — invisible to the seller looking for it, and still
    /// counted as revenue by every report that reads <c>SoldAt</c>.
    /// </remarks>
    private async Task ReturnProductsToStockAsync(SaleDocument document, CancellationToken ct)
    {
        var productIds = document.Items.Where(i => i.ProductId is not null).Select(i => i.ProductId!.Value).ToList();

        if (productIds.Count == 0)
            return;

        var products = await context.Products.Where(p => productIds.Contains(p.Id)).ToListAsync(ct);

        foreach (var product in products)
            product.ReturnToStock();
    }
}
