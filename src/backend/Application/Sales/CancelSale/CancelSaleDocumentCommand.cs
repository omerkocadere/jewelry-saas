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
        [CacheTags.SalesReport, CacheTags.TenantReport, CacheTags.ProfitReport];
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
        var vaultResult = await VaultAccess.FindWritableAsync(
            context,
            currentUser,
            document.VaultId,
            cancellationToken
        );
        if (vaultResult.IsFailure)
            return Result.Failure(vaultResult.Error);

        return await context.ExecuteInTransactionAsync(ct => ReverseAsync(request, document.Id, ct), cancellationToken);
    }

    private async Task<Result> ReverseAsync(CancelSaleDocumentCommand request, int documentId, CancellationToken ct)
    {
        // Re-read inside the transaction: ExecuteInTransactionAsync clears the change tracker before
        // each attempt, so anything loaded outside it is detached by the time we get here.
        var document = await context.SaleDocuments.Include(d => d.Items).FirstAsync(d => d.Id == documentId, ct);

        var at = timeProvider.GetUtcNow();
        var reason = request.Reason?.Trim();

        if (!document.Cancel(at, currentUser.UserId, currentUser.FullName))
            return Result.Failure(SaleErrors.AlreadyCancelled);

        var reversalResult = await ReverseVaultMovementsAsync(document, at, reason, ct);
        if (reversalResult.IsFailure)
            return reversalResult;

        var ledgerResult = await ReverseLedgerEntriesAsync(document, at, reason, ct);
        if (ledgerResult.IsFailure)
            return ledgerResult;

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
        // What the fiş itself moved, on every drawer and account it touched. An undo filed under it is
        // not one of those lines, and is never undone in its turn.
        var movements = await vaultPosting.MovementsOfAsync(VaultSourceKind.SaleDocument, document.Id, ct);
        var originals = movements.Where(m => m.MovementType != VaultMovementType.Reversal).ToList();

        // The same quantity the other way, and nothing else: the fiş's profit goes with the cancelled
        // document, so the drawer has only its metal to give back.
        //
        // A refusal means the drawer has already spent what the fiş put into it. Cancelling would drive
        // the balance negative, which is metal that is not there — the shop has to settle it as its own
        // movement instead.
        return await vaultPosting.ReverseAsync(
            originals,
            new VaultMovementContext(
                at,
                currentUser.UserId,
                currentUser.FullName,
                Description: reason ?? document.DocumentNo
            ),
            ct
        );
    }

    private async Task<Result> ReverseLedgerEntriesAsync(
        SaleDocument document,
        DateTimeOffset at,
        string? reason,
        CancellationToken ct
    )
    {
        // What the fiş itself posted. A correction filed under it is not one of those entries, and is
        // never corrected in its turn.
        var originals = await context
            .CurrentAccountEntries.Where(e =>
                e.SourceKind == CurrentAccountSourceKind.SaleDocument
                && e.SourceId == document.Id
                && e.EntryType != CurrentAccountEntryType.Adjustment
            )
            .ToListAsync(ct);

        return await LedgerPosting.ReverseAsync(
            context,
            originals,
            at,
            currentUser,
            reason ?? document.DocumentNo,
            ct
        );
    }

    /// <summary>
    /// Puts barcoded pieces back on the shelf and clears the sale metadata.
    /// </summary>
    /// <remarks>
    /// The counterpart of the <c>Product.Sold*</c> write on completion. Left out, the ring stays
    /// marked sold on a fiş that no longer exists — invisible to the seller looking for it, and still
    /// listed as sold by its card and the product list's sold filter.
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
