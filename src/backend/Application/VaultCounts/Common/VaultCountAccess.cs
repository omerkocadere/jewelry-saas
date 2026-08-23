using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Common;

/// <summary>
/// Loads an open count sheet this user may work, or says why not.
/// </summary>
/// <remarks>
/// <para>A sheet inherits its drawer's authorization and has none of its own — counting a drawer is
/// working it. This exists so the four commands that touch a sheet cannot each remember the rule
/// differently; one of them would be the one that forgot.</para>
///
/// <para>Every one of those commands needs the sheet open, so that is checked here too. A closed sheet
/// is a 409 rather than a 404: it is right there, it just takes no more figures.</para>
/// </remarks>
internal static class VaultCountAccess
{
    public static async Task<Result<VaultCount>> FindOpenAsync(
        IApplicationDbContext context,
        ICurrentUser user,
        int countId,
        CancellationToken cancellationToken
    )
    {
        var count = await context
            .VaultCounts.Include(c => c.Lines)
            .FirstOrDefaultAsync(c => c.Id == countId, cancellationToken);

        if (count is null)
            return Result.Failure<VaultCount>(VaultCountErrors.NotFound(countId));

        var vaultResult = await VaultAccess.FindWritableAsync(context, user, count.VaultId, cancellationToken);
        if (vaultResult.IsFailure)
            return Result.Failure<VaultCount>(vaultResult.Error);

        if (count.Status != VaultCountStatus.Open)
            return Result.Failure<VaultCount>(VaultCountErrors.NotOpen);

        return Result.Success(count);
    }
}
