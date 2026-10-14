using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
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
/// Where the money went: a drawer the seller works, or one of the shop's bank accounts. <b>Naming one
/// moves it</b> — a collection writes a deposit and a payment a withdrawal, in the same transaction as
/// the ledger entry.
///
/// <para><b>Required whenever money changed hands</b> — a collection or a payment in a currency. It
/// used to be optional, on the reasoning that a havale is at the bank rather than in a till; what that
/// actually produced was ₺100.000 settling a customer's debt and landing nowhere, and a drawer count
/// ₺100.000 over with nothing on any screen to say why. A havale now names the account it landed in,
/// and the counter starts on the store's own kasa, so the rule costs a seller nothing.</para>
///
/// <para>The other two hand-posted types refuse one outright — see
/// <see cref="CurrentAccountErrors.VaultNotForMetalUnit"/> and
/// <see cref="CurrentAccountErrors.VaultNotForCorrection"/>.</para>
/// </param>
/// <remarks>
/// <para><b>Who posts what.</b> A collection and a payment in money are open to every tenant role: the
/// seller at the counter is the one the customer hands the money to, and a flow that person cannot
/// finish is a broken flow. Everything that changes a debt with no money moving stays with the owner
/// and the stock officer — an opening balance and a correction
/// (<see cref="CurrentAccountErrors.CorrectionIsSupervised"/>), and any entry in fine grams, which no
/// drawer can take (<see cref="CurrentAccountErrors.MetalEntryIsSupervised"/>).</para>
///
/// <para>One command rather than a <c>RecordCollection</c> and a <c>RecordPayment</c> that would differ
/// by a single enum value: this is the ledger's own factory signature, and two handlers around it
/// would be two places for the sign convention to be got wrong. The counter still shows two
/// buttons.</para>
///
/// <para><b>No trade rate.</b> A collection settles a debt; it is not a trade, and it earns the shop
/// nothing. What the money is worth in has is the Kasa screen's to say at today's rate, not a figure
/// this entry has to seal. The one rate it reads is its lira value for the identification threshold, and
/// only a card that is ever asked for identification waits on it.</para>
/// </remarks>
public sealed record PostCurrentAccountEntryCommand(
    int CounterpartyId,
    SettlementUnit Unit,
    decimal Amount,
    CurrentAccountEntryType EntryType,
    LedgerDirection? Direction,
    DateTimeOffset? OccurredAt,
    int? VaultId,
    string? Description,
    /// <summary>
    /// The identification taken for this customer after the counter was asked for one (MASAK, Tedbirler Yön. md. 5/2):
    /// the id of what <c>RecordIdentityVerification</c> returned. Null until asked.
    /// </summary>
    int? IdentityVerificationId = null,
    /// <summary>The seller's answer to "are these transactions linked?", sent when the counter asked. Null until asked.</summary>
    LinkedAnswer? LinkedAnswer = null
) : ICommand<int>, ITenantScoped;

internal sealed class PostCurrentAccountEntryCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    VaultPosting vaultPosting,
    TimeProvider timeProvider,
    IComplianceScreening screening,
    LiraValuation liraValuation,
    IdentificationGate identification
) : ICommandHandler<PostCurrentAccountEntryCommand, int>
{
    public async Task<Result<int>> Handle(PostCurrentAccountEntryCommand request, CancellationToken cancellationToken)
    {
        if (!request.EntryType.IsPostableByHand())
            return Result.Failure<int>(CurrentAccountErrors.EntryTypeNotPostable(request.EntryType));

        // The endpoint admits the counter, because taking and paying money against a debt is the
        // counter's job. The two types that move a balance with no money changing hands are not.
        if (request.EntryType.NaturalSign() is null && !currentUser.CanManageStore)
            return Result.Failure<int>(CurrentAccountErrors.CorrectionIsSupervised);

        // Nor the has gram kind of either: it names no drawer, so it moves a balance and nothing else.
        if (request.Unit.IsMetal() && !currentUser.CanManageStore)
            return Result.Failure<int>(CurrentAccountErrors.MetalEntryIsSupervised);

        if (request.VaultId is { } vaultId)
        {
            // A drawer has no row that means "has gram", and a correction moves no money at all.
            // Both are refused rather than ignored: a field that quietly does nothing is how a till
            // comes to disagree with what is in it.
            if (request.Unit.IsMetal())
                return Result.Failure<int>(CurrentAccountErrors.VaultNotForMetalUnit);

            if (request.EntryType.NaturalSign() is null)
                return Result.Failure<int>(CurrentAccountErrors.VaultNotForCorrection);

            // A drawer by the seller's own right to it; a bank account by being named, the way a card
            // tender names one — see VaultAccess.FindSettlementTargetAsync.
            var target = await VaultAccess.FindSettlementTargetAsync(context, currentUser, vaultId, cancellationToken);
            if (target.IsFailure)
                return Result.Failure<int>(target.Error);
        }

        // A supplier's account is posted to by those who may read it — see CounterpartyAccess. To a
        // seller the card is not there, which is also the answer for one that does not exist.
        var visible = await CounterpartyAccess.EnsureVisibleAsync(
            context,
            currentUser,
            request.CounterpartyId,
            cancellationToken
        );
        if (visible.IsFailure)
            return Result.Failure<int>(visible.Error);

        // Money taken from or paid to a listed person is what 6415 md. 13/1 and 13/5 forbid, so it is held for the owner
        // like a fiş. A correction and an opening balance move none and are the owner's own bookkeeping. Out here, not in
        // WriteAsync: the screening may ask MASAK, and the transaction below is replayed on a transient fault.
        decimal? amountTry = null;
        if (request.EntryType is CurrentAccountEntryType.Collection or CurrentAccountEntryType.Payment)
        {
            var held = await screening.ScreenAsync(
                currentUser.TenantId!.Value,
                request.CounterpartyId,
                ScreeningTrigger.CurrentAccountEntry,
                cancellationToken
            );
            if (held)
                return Result.Failure<int>(ComplianceErrors.ApprovalRequired);

            // Its value in lira, for the identification threshold. Read here, outside the transaction, like the rate of a
            // fiş; no rate, no guess — but a missing one stops only a card that is ever asked for identification: a payment
            // in grams to a workshop does not wait on a rate it has no use for. Its value is still written when it is known.
            amountTry = await liraValuation.OfEntryAsync(request.Unit, request.Amount, cancellationToken);
            if (amountTry is null && await identification.AppliesToAsync(request.CounterpartyId, cancellationToken))
                return Result.Failure<int>(ComplianceErrors.RateUnavailable);
        }

        return await context.ExecuteInTransactionAsync(ct => WriteAsync(request, amountTry, ct), cancellationToken);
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
        decimal? amountTry,
        CancellationToken cancellationToken
    )
    {
        var account = await context
            .CurrentAccounts.Include(a => a.Balances.Where(b => b.Unit == request.Unit))
            .FirstOrDefaultAsync(a => a.CounterpartyId == request.CounterpartyId, cancellationToken);

        if (account is null)
            return Result.Failure<int>(CurrentAccountErrors.NotFound(request.CounterpartyId));

        if (!account.IsActive)
            return Result.Failure<int>(CurrentAccountErrors.Inactive);

        var occurredAt = request.OccurredAt ?? timeProvider.GetUtcNow();
        var description = request.Description?.Trim();

        // Identification (Tedbirler Yön. md. 5/1-b, 5/2, 22): a collection or a payment of the threshold's size — alone or
        // with the linked ones the seller names — waits for the customer's identity and signature.
        IdentificationPass? identified = null;
        if (amountTry is { } lira)
        {
            var passed = await identification.CheckAsync(
                new IdentificationRequest(
                    request.CounterpartyId,
                    IdentifiedSource.CurrentAccountEntry,
                    request.EntryType == CurrentAccountEntryType.Collection
                        ? TransactionSide.Received
                        : TransactionSide.Gave,
                    lira,
                    occurredAt,
                    request.IdentityVerificationId,
                    request.LinkedAnswer
                ),
                cancellationToken
            );
            if (passed.IsFailure)
                return Result.Failure<int>(passed.Error);
            identified = passed.Value;
        }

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

        if (identified is not null)
            entry.StampIdentification(identified.Stamp);

        await LedgerPosting.ApplyAsync(context, entry, cancellationToken);

        // Saved before the drawer movement so the entry has an id: the movement's transaction points
        // back at it, and one naming source 0 is a till line nothing can ever reconcile to a customer.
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

        // Spent by the entry that was posted under it — in this same transaction, so a refusal below (the till lacks the
        // money) takes the mark back with the rest. A conditional UPDATE: a concurrent transaction that read the same
        // verification as usable loses here.
        if (identified is not null)
        {
            var spent = await identification.SpendAsync(
                identified,
                request.CounterpartyId,
                IdentifiedSource.CurrentAccountEntry,
                entry.Id,
                cancellationToken
            );
            if (spent.IsFailure)
                return Result.Failure<int>(spent.Error);
        }

        if (request.VaultId is not { } vaultId)
            return Result.Success(entry.Id);

        var posted = await PostToDrawerAsync(request, vaultId, entry, occurredAt, description, cancellationToken);

        return posted.IsFailure ? Result.Failure<int>(posted.Error) : Result.Success(entry.Id);
    }

    /// <summary>
    /// Moves the till — or the account — by what the customer handed over, or by what the shop paid out.
    /// </summary>
    /// <remarks>
    /// <para>A collection is money arriving outside any document, which is what
    /// <see cref="VaultMovementType.Deposit"/> means; a payment is the same fact reversed. The vault's
    /// history tells the two apart from a deposit somebody merely typed in by its transaction —
    /// <see cref="VaultSourceKind.CurrentAccountEntry"/> and the entry id.</para>
    ///
    /// <para>A payment can fail with <see cref="VaultErrors.InsufficientQuantity"/> — the shop owes the
    /// customer and the till has not got it — and a bank account refuses money in a currency other than
    /// its own (<see cref="VaultErrors.BankHoldsOnlyItsOwnMoney"/>). Both are ordinary counter
    /// conditions and 409s, and the whole transaction rolls back rather than leaving the ledger settled
    /// and the vault untouched.</para>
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
        var transaction = await vaultPosting.EnsureTransactionAsync(
            vaultId,
            VaultSourceKind.CurrentAccountEntry,
            entry.Id,
            occurredAt,
            cancellationToken
        );

        var movement = VaultMovement.Create(
            transaction,
            ValuableRef.From(ValuableKind.Cash, request.Unit, null, null),
            request.Amount,
            request.EntryType == CurrentAccountEntryType.Collection
                ? VaultMovementType.Deposit
                : VaultMovementType.Withdrawal,
            new VaultMovementContext(occurredAt, currentUser.UserId, currentUser.FullName, description)
        );

        var posted = await vaultPosting.ApplyAsync(movement, cancellationToken);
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
