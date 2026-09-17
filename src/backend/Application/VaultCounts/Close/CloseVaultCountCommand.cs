using KuyumSmart.Application.VaultCounts.Common;
using KuyumSmart.Domain.Valuables;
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
/// </remarks>
public sealed record CloseVaultCountCommand(int CountId) : ICommand, ITenantScoped;

internal sealed class CloseVaultCountCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<CloseVaultCountCommand>
{
    public async Task<Result> Handle(CloseVaultCountCommand request, CancellationToken cancellationToken)
    {
        var countResult = await VaultCountAccess.FindOpenAsync(context, currentUser, request.CountId, cancellationToken);
        if (countResult.IsFailure)
            return Result.Failure(countResult.Error);

        var count = countResult.Value;

        if (!count.Lines.Any(l => l.CountedQuantity is not null))
            return Result.Failure(VaultCountErrors.NothingCounted);

        // Read, never tracked: nothing here moves a balance. The figure each line is measured against
        // is what the drawer holds now — see VaultCount.Settle for why never the sheet's frozen one.
        var live = await context
            .VaultBalances.AsNoTracking()
            .Where(b => b.VaultId == count.VaultId)
            .Select(b => new
            {
                b.Kind,
                b.Currency,
                b.Purity,
                b.GoldCoinId,
                b.Quantity,
            })
            .ToListAsync(cancellationToken);

        var held = live.ToDictionary(
            b => ValuableRef.From(b.Kind, b.Currency, b.Purity, b.GoldCoinId),
            b => b.Quantity
        );

        foreach (var line in count.Lines)
            count.Settle(line, held.GetValueOrDefault(line.Asset));

        if (!count.Close(currentUser.UserId!.Value, timeProvider.GetUtcNow()))
            return Result.Failure(VaultCountErrors.NotOpen);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The other seller sharing this drawer closed or cancelled the sheet first. Reload and look
            // at what they recorded rather than overwriting it.
            return Result.Failure(VaultErrors.BalanceChanged);
        }

        return Result.Success();
    }
}
