using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.BankAccounts.DeleteBankAccount;

/// <summary>
/// Removes a bank account that no document names.
/// </summary>
/// <remarks>
/// Refused once any transfer points at it: the fiş has to keep printing where the money landed. The
/// tenant closes it instead, which keeps it off the picker and on the old documents.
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
        var account = await context.Vaults.FirstOrDefaultAsync(
            v => v.Id == request.Id && v.Kind == VaultKind.Bank,
            cancellationToken
        );

        if (account is null)
            return Result.Failure(SaleErrors.BankAccountNotFound(request.Id));

        // Two ways it can be spoken for, and both have to be asked now that an account is a holding.
        // A document naming it must keep printing where its money went; a balance or a movement means
        // the account has a history, and removing it would leave figures explaining nothing.
        var inUse =
            await context.SaleDocumentTenders.AnyAsync(t => t.SettlementVaultId == request.Id, cancellationToken)
            || await context.VaultMovements.AnyAsync(m => m.VaultId == request.Id, cancellationToken);

        if (inUse)
            return Result.Failure(SaleErrors.BankAccountInUse);

        context.Vaults.Remove(account);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
