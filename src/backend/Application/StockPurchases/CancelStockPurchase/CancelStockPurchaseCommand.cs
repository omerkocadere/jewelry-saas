using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.StockPurchases.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.StockPurchases;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.StockPurchases.CancelStockPurchase;

/// <summary>
/// Reverses a stock purchase: the goods come back out of the drawer, the debt comes off the supplier's
/// account, and nothing is deleted.
/// </summary>
/// <remarks>
/// <para><b>Reversal, not deletion</b> — the same reason a fiş is cancelled rather than removed: the
/// original lines stay, so the drawer and the account can still be reconstructed for the moment
/// before. A purchase typed wrong is cancelled and typed again; there is no edit.</para>
///
/// <para><b>Only while the drawer still holds the goods.</b> Once pieces have been labelled, moved or
/// sold out of them, taking the purchase back would drive the balance below nothing — metal that is
/// not there. It is refused, and the drawer has to be corrected by hand first.</para>
/// </remarks>
public sealed record CancelStockPurchaseCommand(int Id, string? Reason) : ICommand, ITenantScoped;

internal sealed class CancelStockPurchaseCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    VaultPosting vaultPosting,
    TimeProvider timeProvider
) : ICommandHandler<CancelStockPurchaseCommand>
{
    public async Task<Result> Handle(CancelStockPurchaseCommand request, CancellationToken cancellationToken)
    {
        var purchase = await context
            .StockPurchases.AsNoTracking()
            .Accessible(context, currentUser)
            .Where(p => p.Id == request.Id)
            .Select(p => new { p.Status, p.VaultId })
            .FirstOrDefaultAsync(cancellationToken);

        if (purchase is null)
            return Result.Failure(StockPurchaseErrors.NotFound(request.Id));

        if (purchase.Status == StockPurchaseStatus.Cancelled)
            return Result.Failure(StockPurchaseErrors.AlreadyCancelled);

        // The same rule that governed writing it: only someone who may write to that drawer may take
        // its contents back out.
        var vaultResult = await VaultAccess.FindWritableAsync(
            context,
            currentUser,
            purchase.VaultId,
            cancellationToken
        );
        if (vaultResult.IsFailure)
            return Result.Failure(vaultResult.Error);

        return await context.ExecuteInTransactionAsync(ct => ReverseAsync(request, ct), cancellationToken);
    }

    private async Task<Result> ReverseAsync(CancelStockPurchaseCommand request, CancellationToken ct)
    {
        // Read inside the transaction: ExecuteInTransactionAsync clears the change tracker before each
        // attempt, so anything loaded outside it is detached by the time we get here.
        var purchase = await context.StockPurchases.FirstAsync(p => p.Id == request.Id, ct);

        var at = timeProvider.GetUtcNow();
        var reason = request.Reason.TrimToNull();

        if (!purchase.Cancel(at, currentUser.UserId, currentUser.FullName))
            return Result.Failure(StockPurchaseErrors.AlreadyCancelled);

        var reversed = await ReverseVaultMovementsAsync(purchase, at, reason, ct);
        if (reversed.IsFailure)
            return reversed;

        var ledgerResult = await ReverseLedgerEntriesAsync(purchase, at, reason, ct);
        if (ledgerResult.IsFailure)
            return ledgerResult;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(StockPurchaseErrors.DocumentChanged);
        }

        return Result.Success();
    }

    /// <remarks>
    /// Derived from the drawer's own history rather than recomputed from the lines, as a fiş's
    /// cancellation is: a line says what was agreed, a movement what actually moved, and only the
    /// second has to come back out.
    /// </remarks>
    private async Task<Result> ReverseVaultMovementsAsync(
        StockPurchase purchase,
        DateTimeOffset at,
        string? reason,
        CancellationToken ct
    )
    {
        var originals = await vaultPosting.MovementsOfAsync(VaultSourceKind.StockPurchase, purchase.Id, ct);

        // The reason when one was given, and otherwise nothing: the reversals are read in the block
        // the purchase's number already heads.
        var posted = await vaultPosting.ReverseAsync(
            originals,
            new VaultMovementContext(at, currentUser.UserId, currentUser.FullName, reason),
            ct
        );

        // The one refusal a reversal of arrivals can meet is a drawer that has already let the goods
        // go. Said as what it means for the purchase, not as the drawer's bare "not enough".
        return posted.IsFailure && posted.Error == VaultErrors.InsufficientQuantity
            ? Result.Failure(StockPurchaseErrors.GoodsNoLongerInDrawer)
            : posted;
    }

    private async Task<Result> ReverseLedgerEntriesAsync(
        StockPurchase purchase,
        DateTimeOffset at,
        string? reason,
        CancellationToken ct
    )
    {
        var originals = await context
            .CurrentAccountEntries.Where(e =>
                e.SourceKind == CurrentAccountSourceKind.StockPurchase && e.SourceId == purchase.Id
            )
            .ToListAsync(ct);

        // Each comes off the supplier's statement as a correction, with the purchase beside it.
        return await LedgerPosting.ReverseAsync(
            context,
            originals,
            at,
            currentUser,
            reason ?? purchase.Number,
            ct
        );
    }
}
