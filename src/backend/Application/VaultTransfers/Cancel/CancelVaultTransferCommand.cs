using KuyumSmart.Application.VaultTransfers.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultTransfers.Cancel;

/// <summary>
/// The sending side takes a pending transfer back: the value returns to the source drawer.
/// </summary>
/// <remarks>
/// Only the person who started it, or an admin. A receiving-side refusal is a rejection — a different
/// word for the shop and a different row in the history, because "I changed my mind" and "I would not
/// accept this" are not the same thing to look back on.
/// </remarks>
public sealed record CancelVaultTransferCommand(int TransferId, string? Note)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    // Writes vault movements, so the position replay behind them is now stale. It is the first
    // cached figure a drawer movement can invalidate — every other drawer figure is read live.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.VaultPosition];
}

internal sealed class CancelVaultTransferCommandHandler(
    IApplicationDbContext context,
    VaultPosting vaultPosting,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<CancelVaultTransferCommand>
{
    public async Task<Result> Handle(CancelVaultTransferCommand request, CancellationToken cancellationToken)
    {
        var header = await context
            .VaultTransfers.AsNoTracking()
            .Where(t => t.Id == request.TransferId)
            .Select(t => new { t.Status, t.CreatedBy })
            .FirstOrDefaultAsync(cancellationToken);

        if (header is null)
            return Result.Failure(VaultTransferErrors.NotFound(request.TransferId));

        if (header.Status != VaultTransferStatus.Pending)
            return Result.Failure(VaultTransferErrors.NotPending);

        if (header.CreatedBy != currentUser.UserId && !currentUser.IsAnyAdmin)
            return Result.Failure(VaultTransferErrors.NotInitiator);

        return await context.ExecuteInTransactionAsync(ct => WriteAsync(request, ct), cancellationToken);
    }

    /// <inheritdoc cref="Review.ReviewVaultTransferCommandHandler"/>
    /// <remarks>
    /// Loaded in here, not above: <c>ExecuteInTransactionAsync</c> clears the change tracker before
    /// each attempt, and a transfer read outside would be detached — its <c>Cancel</c> writing nothing
    /// at all, silently, while the reversal movements saved normally.
    /// </remarks>
    private async Task<Result> WriteAsync(CancelVaultTransferCommand request, CancellationToken cancellationToken)
    {
        var transfer = await context
            .VaultTransfers.Include(t => t.Items)
            .FirstOrDefaultAsync(t => t.Id == request.TransferId, cancellationToken);

        if (transfer is null)
            return Result.Failure(VaultTransferErrors.NotFound(request.TransferId));

        var now = timeProvider.GetUtcNow();

        if (!transfer.Cancel(currentUser.UserId!.Value, now, request.Note?.Trim()))
            return Result.Failure(VaultTransferErrors.NotPending);

        var posted = await VaultTransferPosting.PostAsync(
            context,
            vaultPosting,
            transfer,
            currentUser,
            VaultTransferPosting.Leg.BackToSource,
            now,
            cancellationToken
        );
        if (posted.IsFailure)
            return posted;

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(VaultErrors.BalanceChanged);
        }

        return Result.Success();
    }
}
