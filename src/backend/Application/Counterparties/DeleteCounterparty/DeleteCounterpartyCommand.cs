using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.DeleteCounterparty;

/// <summary>Soft-deletes a customer card.</summary>
/// <remarks>
/// <para>Refused while the account is unsettled. Removing a customer who still owes money — or is owed
/// it — would erase the debt with no record of it ever existing, and the ledger's whole promise is that
/// nothing disappears silently.</para>
///
/// <para>Refused too once the customer's identity was taken: the identification records are kept for eight years and the
/// card is the only way into them.</para>
///
/// <para><b>The account is closed with the card.</b> It keeps its history, but it takes no new entry —
/// a cancelled old fiş or purchase included (<c>LedgerPosting.ReverseAsync</c>). Left open, that
/// reversal would put a balance on a card no screen can open, which is the debt the guard above exists
/// to prevent.</para>
/// </remarks>
public sealed record DeleteCounterpartyCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCounterpartyCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteCounterpartyCommand>
{
    public async Task<Result> Handle(DeleteCounterpartyCommand request, CancellationToken cancellationToken)
    {
        var counterparty = await context.Counterparties.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

        if (counterparty is null)
            return Result.Failure(CounterpartyErrors.NotFound(request.Id));

        var hasOpenBalance = await context
            .CurrentAccounts.Where(a => a.CounterpartyId == request.Id)
            .SelectMany(a => a.Balances)
            .AnyAsync(b => b.Balance != 0, cancellationToken);

        if (hasOpenBalance)
            return Result.Failure(CounterpartyErrors.HasOpenBalance);

        if (await context.IdentityVerifications.AnyAsync(v => v.CounterpartyId == request.Id, cancellationToken))
            return Result.Failure(CounterpartyErrors.HasIdentification);

        // Removed before the account is tracked, not after: Remove runs EF's immediate cascade over
        // whatever it already tracks, and a tracked account on this Restrict relationship is a severed
        // required dependent — it throws. Read afterwards, the account attaches beside a card the soft-
        // delete interceptor then turns into an update, and both go in the one SaveChanges below.
        context.Counterparties.Remove(counterparty);

        var account = await context.CurrentAccounts.FirstOrDefaultAsync(
            a => a.CounterpartyId == request.Id,
            cancellationToken
        );
        account?.Close();

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
