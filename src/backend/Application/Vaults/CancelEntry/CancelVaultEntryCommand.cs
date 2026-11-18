using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Vaults.CancelEntry;

/// <summary>
/// Takes back a movement typed in by hand: every line it wrote gets its opposite, and nothing is
/// deleted.
/// </summary>
/// <param name="TransactionId">The entry — the <c>Id</c> the drawer's history lists it under.</param>
/// <param name="Reason">Why, shown on the history beside the entry's own note. Optional.</param>
/// <remarks>
/// <para><b>Only a hand-typed entry.</b> A fiş, a transfer and a cari collection each have a document
/// that has to be undone with its movements, and each is undone where it was made — see
/// <see cref="VaultErrors.NotHandTyped"/>.</para>
///
/// <para><b>Whoever may type into the drawer may take an entry back.</b> The tenant's ruling: a seller
/// can already record the opposite movement on their own drawer, so a cancel gives them nothing they
/// did not have — and unlike the opposite movement it leaves the mistake marked as one, with their name
/// on the undo. <see cref="VaultAccess.FindWritableAsync"/> answers it, as it does for recording.</para>
///
/// <para><b>A drawer that has since spent what the entry put in refuses.</b> Taking back a ₺5.000
/// deposit from a drawer now holding ₺1.000 would be money that is not there; the reversal is refused
/// with <see cref="VaultErrors.InsufficientQuantity"/>, and the tenant settles it as its own movement.</para>
///
/// <para>How the undo is built and dated is <see cref="HandTypedEntries"/>, shared with an entry
/// recorded in place of a wrong one (<c>RecordVaultMovementCommand.Replaces</c>).</para>
/// </remarks>
public sealed record CancelVaultEntryCommand(int VaultId, int TransactionId, string? Reason) : ICommand, ITenantScoped;

internal sealed class CancelVaultEntryCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    VaultPosting vaultPosting,
    TimeProvider timeProvider
) : ICommandHandler<CancelVaultEntryCommand>
{
    public async Task<Result> Handle(CancelVaultEntryCommand request, CancellationToken cancellationToken)
    {
        var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, request.VaultId, cancellationToken);
        if (vaultResult.IsFailure)
            return Result.Failure(vaultResult.Error);

        var entry = await HandTypedEntries.FindCancellableAsync(
            context,
            request.VaultId,
            request.TransactionId,
            cancellationToken
        );
        if (entry.IsFailure)
            return Result.Failure(entry.Error);

        var reversals = await HandTypedEntries.ReversalsAsync(
            context,
            entry.Value,
            currentUser,
            request.Reason?.Trim(),
            timeProvider.GetUtcNow(),
            cancellationToken
        );

        await vaultPosting.LoadBalancesAsync([request.VaultId], cancellationToken);

        var posted = await vaultPosting.ApplyAllAsync(reversals, cancellationToken);
        if (posted.IsFailure)
            return posted;

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A sale, another entry, or a second tap on this same cancel moved the drawer first — a
            // "Düzelt" of this entry included, even one that nets to nought (VaultPosting.ApplyAsync
            // writes every row it touches). Retry, do not merge: a retried double cancel finds the entry
            // already taken back.
            return Result.Failure(VaultErrors.BalanceChanged);
        }

        return Result.Success();
    }
}
