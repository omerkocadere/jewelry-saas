using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Cancel;

/// <summary>
/// Abandons an open count sheet. Nothing is written; the drawer is exactly as it was.
/// </summary>
/// <remarks>
/// Cancelled rather than deleted, so the drawer's history still shows that somebody started counting
/// and stopped — which is the question a manager asks when the figures look odd the next morning.
/// </remarks>
public sealed record CancelVaultCountCommand(int CountId) : ICommand, ITenantScoped;

internal sealed class CancelVaultCountCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<CancelVaultCountCommand>
{
    public async Task<Result> Handle(CancelVaultCountCommand request, CancellationToken cancellationToken)
    {
        var countResult = await VaultCountAccess.FindOpenAsync(
            context,
            currentUser,
            request.CountId,
            cancellationToken
        );
        if (countResult.IsFailure)
            return Result.Failure(countResult.Error);

        if (!countResult.Value.Cancel(currentUser.UserId!.Value, timeProvider.GetUtcNow()))
            return Result.Failure(VaultCountErrors.NotOpen);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The other seller sharing this drawer closed the sheet while this one was cancelling it.
            return Result.Failure(VaultCountErrors.Changed);
        }

        return Result.Success();
    }
}
