using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.BankAccounts.SaveBankAccount;

/// <summary>
/// Creates or edits one of the shop's bank accounts.
/// </summary>
/// <param name="Id">Null to create.</param>
/// <param name="Currency">
/// Required when opening, and <b>refused</b> when editing — see the remarks.
/// </param>
/// <remarks>
/// <para>One command rather than a create and an update that would differ by a null check: the fields
/// are the same four, and two handlers would be two places for the name-uniqueness rule to drift.</para>
///
/// <para><b>The currency is set once, when the account is opened.</b> Changing it under a balance would
/// leave lira booked as dollars with nothing to reconcile against, and a shop with a second currency
/// has a second account at the bank anyway. Editing one therefore touches its name, its number and
/// whether it is open — never what it is denominated in.</para>
///
/// <para><b>Which is why an edit may not carry one at all.</b> It used to: the field was accepted,
/// the update branch never read it, and the screen left the box editable — so an admin switched TRY
/// to USD, got a green "güncellendi", reopened the dialog and found TRY. Accepted-and-dropped is the
/// failure the fiş's own card rules were rewritten to close, and the cure is the same one: make it
/// unrepresentable rather than ignored. Nullable here, and the validator refuses a non-null on an
/// edit and a null on an opening.</para>
/// </remarks>
public sealed record SaveBankAccountCommand(
    int? Id,
    string Name,
    string? Iban,
    SettlementUnit? Currency,
    bool IsActive
)
    : ICommand<int>,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.BankAccounts];
}

internal sealed class SaveBankAccountCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveBankAccountCommand, int>
{
    public async Task<Result<int>> Handle(SaveBankAccountCommand request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();

        // Against every vault, not only the bank ones: a drawer and an account are both things a
        // person picks out of the same transfer list, so one name has to mean one place.
        var taken = await context
            .Vaults.OfAnyKind()
            .AnyAsync(v => v.Name == name && (request.Id == null || v.Id != request.Id), cancellationToken);

        if (taken)
            return Result.Failure<int>(VaultErrors.NameAlreadyExists(name));

        var iban = request.Iban?.Replace(" ", string.Empty).ToUpperInvariant();

        if (request.Id is not { } id)
        {
            // The validator refuses a metal and a money nothing prices, so this cannot throw from the
            // screen. It is the backstop for a caller that went round it.
            var opened = Vault.OpenBankAccount(name, request.Currency!.Value, iban);
            opened.IsActive = request.IsActive;
            context.Vaults.Add(opened);

            await context.SaveChangesAsync(cancellationToken);

            return Result.Success(opened.Id);
        }

        var account = await context.Vaults.FirstOrDefaultAsync(
            v => v.Id == id && v.Kind == VaultKind.Bank,
            cancellationToken
        );

        if (account is null)
            return Result.Failure<int>(SaleErrors.BankAccountNotFound(id));

        account.Name = name;
        account.UpdateIban(iban);
        account.IsActive = request.IsActive;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success(account.Id);
    }
}
