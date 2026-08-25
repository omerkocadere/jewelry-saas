using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Start;

/// <summary>
/// Opens a count sheet for a drawer, pre-filled with what the book says it holds.
/// </summary>
/// <remarks>
/// <para>The morning check and the evening count are the same command. Opening the day is a count whose
/// expected figures happen to be yesterday's closing ones; giving it its own flow would be two code
/// paths for one act, one of which would eventually get the sign wrong.</para>
///
/// <para>Rows that have reached zero are left off the sheet. An emptied drawer keeps its balance row so
/// the history stays addressable, but a phone sheet listing thirty "0 çeyrek" rows is one nobody
/// finishes. Anything genuinely found that the book has no row for is added as a surplus line.</para>
/// </remarks>
public sealed record StartVaultCountCommand(int VaultId, string? Notes) : ICommand<int>, ITenantScoped;

internal sealed class StartVaultCountCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<StartVaultCountCommand, int>
{
    public async Task<Result<int>> Handle(StartVaultCountCommand request, CancellationToken cancellationToken)
    {
        var vaultResult = await VaultAccess.FindWritableAsync(context, currentUser, request.VaultId, cancellationToken);
        if (vaultResult.IsFailure)
            return Result.Failure<int>(vaultResult.Error);

        var alreadyOpen = await context.VaultCounts.AnyAsync(
            c => c.VaultId == request.VaultId && c.Status == VaultCountStatus.Open,
            cancellationToken
        );

        // Checked here so the caller reads a sentence instead of a unique-index violation. The index is
        // still what guarantees it — this check loses the race, and losing it is fine.
        if (alreadyOpen)
            return Result.Failure<int>(VaultCountErrors.AlreadyOpen(request.VaultId));

        var balances = await context
            .VaultBalances.AsNoTracking()
            .Where(b => b.VaultId == request.VaultId && b.Quantity != 0)
            .ToListAsync(cancellationToken);

        var count = VaultCount.Open(
            request.VaultId,
            timeProvider.GetUtcNow(),
            request.Notes?.Trim(),
            [.. balances.Select(b => VaultCountLine.Open(b.Asset, b.Quantity))]
        );

        context.VaultCounts.Add(count);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index fired: somebody else opened a sheet on this drawer between the
            // check above and this insert. Two sellers sharing a drawer both tapping "say" is exactly
            // the case the index exists for.
            return Result.Failure<int>(VaultCountErrors.AlreadyOpen(request.VaultId));
        }

        return Result.Success(count.Id);
    }
}
