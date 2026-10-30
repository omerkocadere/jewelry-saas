using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.VaultCounts.Close;

/// <summary>
/// Closes a count sheet: every counted line records how far it is from what the drawer holds.
/// </summary>
/// <remarks>
/// <para><b>Writes nothing to the drawer.</b> The sheet is the finding — counted, expected, and the
/// difference at the moment of closing — and correcting a real shortage is the admin's decision, made
/// by hand with a movement that says what happened. See <see cref="VaultCount"/>.</para>
///
/// <para>An <b>uncounted line is left alone.</b> A drawer carries thirty asset rows and a seller counts
/// the ten that matter; reading the other twenty as zero would report the whole drawer missing on the
/// strength of what nobody looked at.</para>
///
/// <para><b>The drawer holds still while the sheet closes.</b> Each difference is measured against the
/// balance at the close, and a sale landing between that read and the save would leave the sheet
/// measured against a drawer that no longer exists — and, across two rows, against half of one fiş. So
/// the balances are read under an update lock inside the close's own transaction
/// (<see cref="VaultBalanceRows.HeldFor"/>): a sale on this drawer waits the few milliseconds until the
/// sheet is saved, then goes through against balances the close never touched. Only this drawer: the
/// read seeks its own rows, so every other drawer and every other tenant carries on. Nothing is refused —
/// failing the close whenever a balance moved would put a busy counter's evening close in a retry
/// loop.</para>
/// </remarks>
public sealed record CloseVaultCountCommand(int CountId) : ICommand, ITenantScoped;

internal sealed class CloseVaultCountCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<CloseVaultCountCommand>
{
    public Task<Result> Handle(CloseVaultCountCommand request, CancellationToken cancellationToken) =>
        context.ExecuteInTransactionAsync(ct => CloseAsync(request.CountId, ct), cancellationToken);

    /// <remarks>
    /// Everything is read in here: <c>ExecuteInTransactionAsync</c> clears the change tracker before each
    /// attempt, so a sheet loaded outside would be detached by now and its close would save nothing.
    /// </remarks>
    private async Task<Result> CloseAsync(int countId, CancellationToken cancellationToken)
    {
        var countResult = await VaultCountAccess.FindOpenAsync(context, currentUser, countId, cancellationToken);
        if (countResult.IsFailure)
            return Result.Failure(countResult.Error);

        var count = countResult.Value;

        if (!count.Lines.Any(l => l.CountedQuantity is not null))
            return Result.Failure(VaultCountErrors.NothingCounted);

        var rows = await VaultBalanceRows.RowsAsync(
            VaultBalanceRows.HeldFor(context, count.VaultId),
            cancellationToken
        );
        var held = rows.ToDictionary(r => r.Asset, r => r.Quantity);

        // Read after the balances, because it names the moment they describe.
        var closedAt = timeProvider.GetUtcNow();

        foreach (var line in count.Lines)
            count.Settle(line, held.GetValueOrDefault(line.Asset));

        if (!count.Close(currentUser.UserId!.Value, closedAt))
            return Result.Failure(VaultCountErrors.NotOpen);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The sheet's own row version: the other seller sharing this drawer closed or cancelled it
            // first. Reload and read what they recorded rather than overwriting it.
            return Result.Failure(VaultCountErrors.Changed);
        }

        return Result.Success();
    }
}
