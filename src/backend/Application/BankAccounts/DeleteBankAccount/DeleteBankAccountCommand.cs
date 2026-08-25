using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.BankAccounts.DeleteBankAccount;

/// <summary>
/// Removes a bank account that no document names.
/// </summary>
/// <remarks>
/// Refused once any transfer points at it: the fiş has to keep printing where the money landed. The
/// shop closes it instead, which keeps it off the picker and on the old documents.
/// </remarks>
public sealed record DeleteBankAccountCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.BankAccounts];
}

internal sealed class DeleteBankAccountCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteBankAccountCommand>
{
    public async Task<Result> Handle(DeleteBankAccountCommand request, CancellationToken cancellationToken)
    {
        var account = await context.BankAccounts.FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);

        if (account is null)
            return Result.Failure(SaleErrors.BankAccountNotFound(request.Id));

        var inUse = await context.SaleDocumentTenders.AnyAsync(t => t.BankAccountId == request.Id, cancellationToken);

        if (inUse)
            return Result.Failure(SaleErrors.BankAccountInUse);

        context.BankAccounts.Remove(account);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
