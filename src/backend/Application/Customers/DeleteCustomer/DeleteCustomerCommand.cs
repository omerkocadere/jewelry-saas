using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.DeleteCustomer;

/// <summary>Soft-deletes a customer card.</summary>
/// <remarks>
/// Refused while the account is unsettled. Removing a customer who still owes money — or is owed it —
/// would erase the debt with no record of it ever existing, and the ledger's whole promise is that
/// nothing disappears silently.
/// </remarks>
public sealed record DeleteCustomerCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCustomerCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteCustomerCommand>
{
    public async Task<Result> Handle(DeleteCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = await context.Customers.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

        if (customer is null)
            return Result.Failure(CustomerErrors.NotFound(request.Id));

        var hasOpenBalance = await context
            .CurrentAccounts.Where(a => a.CustomerId == request.Id)
            .SelectMany(a => a.Balances)
            .AnyAsync(b => b.Balance != 0, cancellationToken);

        if (hasOpenBalance)
            return Result.Failure(CustomerErrors.HasOpenBalance);

        context.Customers.Remove(customer);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
