using KuyumSmart.Domain.Banking;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.BankAccounts.SaveBankAccount;

/// <summary>
/// Creates or edits one of the shop's bank accounts.
/// </summary>
/// <param name="Id">Null to create.</param>
/// <remarks>
/// One command rather than a create and an update that would differ by a null check: the fields are
/// the same four, and two handlers would be two places for the name-uniqueness rule to drift.
/// </remarks>
public sealed record SaveBankAccountCommand(
    int? Id,
    string Name,
    string? Iban,
    SettlementUnit Currency,
    bool IsActive
) : ICommand<int>, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.BankAccounts];
}

internal sealed class SaveBankAccountCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveBankAccountCommand, int>
{
    public async Task<Result<int>> Handle(SaveBankAccountCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();

        var taken = await context.BankAccounts.AnyAsync(
            a => a.Name == name && (request.Id == null || a.Id != request.Id),
            cancellationToken
        );

        if (taken)
            return Result.Failure<int>(SaleErrors.BankAccountNameAlreadyExists(name));

        var account = request.Id is { } id
            ? await context.BankAccounts.FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            : new BankAccount();

        if (account is null)
            return Result.Failure<int>(SaleErrors.BankAccountNotFound(request.Id!.Value));

        account.Name = name;
        account.Iban = request.Iban?.Replace(" ", string.Empty).ToUpperInvariant();
        account.Currency = request.Currency;
        account.IsActive = request.IsActive;

        if (request.Id is null)
            context.BankAccounts.Add(account);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(account.Id);
    }
}
