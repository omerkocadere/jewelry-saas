using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.DeleteCounterparty;

/// <summary>Soft-deletes a customer card.</summary>
/// <remarks>
/// Refused while the account is unsettled. Removing a customer who still owes money — or is owed it —
/// would erase the debt with no record of it ever existing, and the ledger's whole promise is that
/// nothing disappears silently.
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

        context.Counterparties.Remove(counterparty);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
