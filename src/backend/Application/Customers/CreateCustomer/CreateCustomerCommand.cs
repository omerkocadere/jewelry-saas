using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.CreateCustomer;

/// <summary>Creates a customer card and opens its current account.</summary>
/// <param name="MarketingConsent">
/// The initial KVKK answer, stamped with the moment the card was made. Every later change goes
/// through <c>SetMarketingConsentCommand</c> so the stamp always says when consent was actually
/// given — an edit form that quietly carried the flag along would date it to the last address change.
/// </param>
/// <param name="Role">
/// Whether the shop sells to the card or buys its goods from it. Left out it is a customer, which is
/// what the counter's quick-add makes; a wholesaler or a workshop is the owner's or a stock officer's
/// to add.
/// </param>
public sealed record CreateCustomerCommand(
    string FullName,
    CustomerType Type,
    CounterpartyRole Role,
    string? PhoneNumber,
    string? Email,
    string? NationalId,
    string? TaxNumber,
    string? TaxOffice,
    string? Address,
    string? City,
    string? Notes,
    bool MarketingConsent,
    IReadOnlyList<int>? TagIds
) : ICommand<int>, ITenantScoped, ICustomerCardFields;

internal sealed class CreateCustomerCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<CreateCustomerCommand, int>
{
    public Task<Result<int>> Handle(CreateCustomerCommand request, CancellationToken cancellationToken)
    {
        // The endpoint admits the counter, which adds the customer in front of it. A supplier's card
        // is not the counter's to make — see CustomerAccess.
        if (!CustomerAccess.MayAssign(currentUser, request.Role))
            return Task.FromResult(Result.Failure<int>(CustomerErrors.RoleIsSupervised));

        // Two saves: the account needs the customer's IDENTITY id, and a customer without an account
        // is a card the POS cannot check a limit against.
        return context.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!CustomerPhoneNumber.TryNormalize(request.PhoneNumber, out var phoneNumber))
                    return Result.Failure<int>(CustomerErrors.PhoneInvalid);

                if (phoneNumber is not null && await PhoneTakenAsync(phoneNumber, ct))
                    return Result.Failure<int>(CustomerErrors.PhoneAlreadyExists(phoneNumber));

                var customer = new Customer
                {
                    FullName = request.FullName.Trim(),
                    Type = request.Type,
                    Role = request.Role,
                    PhoneNumber = phoneNumber,
                    Email = request.Email?.Trim(),
                    NationalId = request.NationalId?.Trim(),
                    TaxNumber = request.TaxNumber?.Trim(),
                    TaxOffice = request.TaxOffice?.Trim(),
                    Address = request.Address?.Trim(),
                    City = request.City?.Trim(),
                    Notes = request.Notes?.Trim(),
                    MarketingConsent = request.MarketingConsent,
                    MarketingConsentAt = request.MarketingConsent ? timeProvider.GetUtcNow() : null,
                };

                var tagsApplied = await CustomerTagAssignment.ApplyAsync(context, customer, request.TagIds, ct);
                if (tagsApplied.IsFailure)
                    return Result.Failure<int>(tagsApplied.Error);

                context.Customers.Add(customer);
                await context.SaveChangesAsync(ct);

                context.CurrentAccounts.Add(CurrentAccount.Open(customer.Id));
                await context.SaveChangesAsync(ct);

                return Result.Success(customer.Id);
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Deleted cards keep their number, so the filtered unique index ignores them — and so must this,
    /// or a shop could never re-add a customer it once removed.
    /// </summary>
    private Task<bool> PhoneTakenAsync(string phoneNumber, CancellationToken ct) =>
        context.Customers.AnyAsync(c => c.PhoneNumber == phoneNumber, ct);
}
