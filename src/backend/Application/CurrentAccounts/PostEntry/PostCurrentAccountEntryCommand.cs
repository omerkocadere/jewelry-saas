using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.PostEntry;

/// <summary>
/// Posts one movement to a customer's current account by hand — a collection over the counter, a
/// payment out, a correction, or the balance a customer walked in with.
/// </summary>
/// <param name="Amount">
/// A positive magnitude. Direction comes from <paramref name="EntryType"/>, never from a sign — see
/// <see cref="CurrentAccountEntry.Create"/>.
/// </param>
/// <param name="Direction">
/// Required for the two types that genuinely go both ways, a correction and an opening balance.
/// Ignored for the rest, whose direction is fixed by what they are.
/// </param>
/// <param name="OccurredAt">
/// When it happened at the counter. Defaults to now — a jeweler entering yesterday's collection in
/// the morning needs it dated yesterday, or the ageing is wrong by a day for the rest of its life.
/// </param>
/// <param name="VaultId">
/// The drawer the money or metal physically moved through. Recorded but not yet enforced: vaults
/// arrive with the next phase, and until they do a collection is a ledger fact with no drawer to
/// name.
/// </param>
/// <remarks>
/// One command rather than a <c>RecordCollection</c> and a <c>RecordPayment</c> that would differ by
/// a single enum value: this is the ledger's own factory signature, and two handlers around it would
/// be two places for the sign convention to be got wrong. The counter still shows two buttons.
/// </remarks>
public sealed record PostCurrentAccountEntryCommand(
    int CustomerId,
    SettlementUnit Unit,
    decimal Amount,
    CurrentAccountEntryType EntryType,
    LedgerDirection? Direction,
    DateTimeOffset? OccurredAt,
    int? VaultId,
    string? Description
) : ICommand<int>, ITenantScoped;

internal sealed class PostCurrentAccountEntryCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<PostCurrentAccountEntryCommand, int>
{
    public async Task<Result<int>> Handle(
        PostCurrentAccountEntryCommand request,
        CancellationToken cancellationToken
    )
    {
        if (!request.EntryType.IsPostableByHand())
            return Result.Failure<int>(CurrentAccountErrors.EntryTypeNotPostable(request.EntryType));

        if (!await context.Customers.AnyAsync(c => c.Id == request.CustomerId, cancellationToken))
            return Result.Failure<int>(CustomerErrors.NotFound(request.CustomerId));

        var account = await context
            .CurrentAccounts.Include(a => a.Balances.Where(b => b.Unit == request.Unit))
            .FirstOrDefaultAsync(a => a.CustomerId == request.CustomerId, cancellationToken);

        if (account is null)
            return Result.Failure<int>(CurrentAccountErrors.NotFound(request.CustomerId));

        if (!account.IsActive)
            return Result.Failure<int>(CurrentAccountErrors.Inactive);

        var entry = CurrentAccountEntry.Create(
            account.Id,
            request.Unit,
            request.Amount,
            request.EntryType,
            new CurrentAccountEntryContext(
                request.OccurredAt ?? timeProvider.GetUtcNow(),
                currentUser.UserId,
                // Snapshotted, not joined: the statement has to keep reading correctly after the
                // seller leaves and their user row is soft-deleted.
                currentUser.FullName,
                CurrentAccountSourceKind.Manual,
                SourceId: null,
                request.VaultId,
                request.Description?.Trim()
            ),
            request.Direction
        );

        var balance = account.Balances.FirstOrDefault(b => b.Unit == request.Unit);

        if (balance is null)
        {
            balance = CurrentAccountBalance.Open(account.Id, request.Unit);
            context.CurrentAccountBalances.Add(balance);
        }

        balance.Post(entry);
        context.CurrentAccountEntries.Add(entry);

        try
        {
            // One SaveChanges: the entry and the total it moved are the same fact, and a balance that
            // survives without the movement explaining it is exactly what the ledger promises cannot
            // happen.
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two sellers posted to this customer at once and this one lost the race. Retry, do not
            // merge — the balance this handler read is stale.
            return Result.Failure<int>(CurrentAccountErrors.BalanceChanged);
        }

        return Result.Success(entry.Id);
    }
}
