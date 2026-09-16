using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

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
/// The drawer the money physically passed through. <b>Naming one moves it</b>: a collection writes a
/// deposit into that drawer and a payment writes a withdrawal, in the same transaction as the ledger
/// entry.
///
/// <para>Left null the money did not go through a till — a bank transfer against a debt is real money
/// that is at the bank, exactly as a card tender on a fiş writes no drawer movement. Two of the four
/// hand-posted types refuse a drawer outright; see <see cref="CurrentAccountErrors.VaultNotForMetalUnit"/>
/// and <see cref="CurrentAccountErrors.VaultNotForCorrection"/>.</para>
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
    string? Description,
    /// <summary>
    /// The has gram rate the counter typed, for a write happening while the feed cannot answer.
    /// Ignored entirely whenever the feed can.
    /// </summary>
    /// <remarks>
    /// <para>One figure rather than the fiş's list: these two operations each move exactly one
    /// currency, so there is nothing to disambiguate.</para>
    ///
    /// <para><b>Entered, and the name says so.</b> The screen sends this only when it has shown
    /// somebody a field and somebody has filled it in; the feed's own figure never reaches the
    /// wire.</para>
    /// </remarks>
    decimal? EnteredPureGoldRate = null
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    // Writes vault movements, so the position replay behind them is now stale. It is the first
    // cached figure a drawer movement can invalidate — every other drawer figure is read live.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.VaultPosition];
}

internal sealed class PostCurrentAccountEntryCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    VaultPosting vaultPosting,
    PureGoldRates rates,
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

        if (request.VaultId is { } vaultId)
        {
            // A drawer has no row that means "has gram", and a correction moves no money at all.
            // Both are refused rather than ignored: a field that quietly does nothing is how a till
            // comes to disagree with what is in it.
            if (request.Unit.IsMetal())
                return Result.Failure<int>(CurrentAccountErrors.VaultNotForMetalUnit);

            if (request.EntryType.NaturalSign() is null)
                return Result.Failure<int>(CurrentAccountErrors.VaultNotForCorrection);

            var access = await VaultAccess.FindWritableAsync(context, currentUser, vaultId, cancellationToken);
            if (access.IsFailure)
                return Result.Failure<int>(access.Error);
        }

        if (!await context.Customers.AnyAsync(c => c.Id == request.CustomerId, cancellationToken))
            return Result.Failure<int>(CustomerErrors.NotFound(request.CustomerId));

        // Before anything reaches the drawer: VaultPosting resolves through this same scoped
        // instance, so a rate declared here reaches the movement it writes. Declared after, it would
        // silently do nothing. This entry moves cash in request.Unit, so that is the one currency
        // there is to declare against; ToDisplayCurrency is null for sterling, and a rate typed for a
        // currency the pricing engine cannot value has nothing to attach to.
        //
        // OUTSIDE THE TRANSACTION, AND THAT IS THE POINT. This used to sit in PostToDrawerAsync,
        // inside the lambda ExecuteInTransactionAsync retries: the first attempt declared and then
        // resolved, and a deadlock retry declared again over a currency already settled for this unit
        // of work. PureGoldRates refuses that now, so left where it was a transient fault would have
        // thrown out of a collection that was about to succeed.
        if (request.EnteredPureGoldRate is { } entered && request.Unit.ToDisplayCurrency() is { } currency)
            rates.Declare(currency, entered);

        return await context.ExecuteInTransactionAsync(ct => WriteAsync(request, ct), cancellationToken);
    }

    /// <remarks>
    /// <b>Everything is loaded in here, not before.</b> <c>ExecuteInTransactionAsync</c> clears the
    /// change tracker before each attempt, so an entity read outside it is detached by the time this
    /// runs — and detachment is asymmetric: rows this method <c>Add</c>s still save, while every
    /// <i>mutation</i> writes nothing at all, silently. Here that would be a ledger entry with no
    /// balance behind it, which is precisely what this ledger promises cannot happen.
    /// </remarks>
    private async Task<Result<int>> WriteAsync(
        PostCurrentAccountEntryCommand request,
        CancellationToken cancellationToken
    )
    {
        var account = await context
            .CurrentAccounts.Include(a => a.Balances.Where(b => b.Unit == request.Unit))
            .FirstOrDefaultAsync(a => a.CustomerId == request.CustomerId, cancellationToken);

        if (account is null)
            return Result.Failure<int>(CurrentAccountErrors.NotFound(request.CustomerId));

        if (!account.IsActive)
            return Result.Failure<int>(CurrentAccountErrors.Inactive);

        var occurredAt = request.OccurredAt ?? timeProvider.GetUtcNow();
        var description = request.Description?.Trim();

        var entry = CurrentAccountEntry.Create(
            account.Id,
            request.Unit,
            request.Amount,
            request.EntryType,
            new CurrentAccountEntryContext(
                occurredAt,
                currentUser.UserId,
                // Snapshotted, not joined: the statement has to keep reading correctly after the
                // seller leaves and their user row is soft-deleted.
                currentUser.FullName,
                CurrentAccountSourceKind.Manual,
                SourceId: null,
                request.VaultId,
                description
            ),
            request.Direction
        );

        await LedgerPosting.ApplyAsync(context, entry, cancellationToken);

        // Saved before the drawer movement so the entry has an id: the movement points back at it, and
        // one whose SourceId is zero is a till line nothing can ever reconcile to a customer.
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Two sellers posted to this customer at once and this one lost the race. Retry, do not
            // merge — the balance this handler read is stale.
            return Result.Failure<int>(CurrentAccountErrors.BalanceChanged);
        }

        if (request.VaultId is not { } vaultId)
            return Result.Success(entry.Id);

        var posted = await PostToDrawerAsync(request, vaultId, entry, occurredAt, description, cancellationToken);

        return posted.IsFailure ? Result.Failure<int>(posted.Error) : Result.Success(entry.Id);
    }

    /// <summary>
    /// Moves the till by what the customer handed over, or by what the shop paid out.
    /// </summary>
    /// <remarks>
    /// <para>A collection is money arriving outside any document, which is what
    /// <see cref="VaultMovementType.Deposit"/> means; a payment is the same fact reversed. The drawer's
    /// history tells the two apart from a deposit somebody merely typed in by
    /// <see cref="VaultSourceKind.CurrentAccountEntry"/> and the entry id beside it.</para>
    ///
    /// <para>A payment can fail with <see cref="VaultErrors.InsufficientQuantity"/> — the shop owes the
    /// customer and the till has not got it. That is an ordinary counter condition and a 409, and the
    /// whole transaction rolls back rather than leaving the ledger paid and the drawer untouched.</para>
    /// </remarks>
    private async Task<Result> PostToDrawerAsync(
        PostCurrentAccountEntryCommand request,
        int vaultId,
        CurrentAccountEntry entry,
        DateTimeOffset occurredAt,
        string? description,
        CancellationToken cancellationToken
    )
    {
        var movement = VaultMovement.Create(
            vaultId,
            ValuableRef.From(ValuableKind.Cash, request.Unit, null, null),
            request.Amount,
            request.EntryType == CurrentAccountEntryType.Collection
                ? VaultMovementType.Deposit
                : VaultMovementType.Withdrawal,
            new VaultMovementContext(
                occurredAt,
                currentUser.UserId,
                currentUser.FullName,
                VaultSourceKind.CurrentAccountEntry,
                entry.Id,
                Description: description
            )
        );

        var posted = await vaultPosting.ApplyAsync(movement, MovementBasis.Market, cancellationToken);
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
