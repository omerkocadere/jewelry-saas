using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.UpdateCustomer;

/// <summary>Edits a customer card.</summary>
/// <param name="TagIds">
/// <c>null</c> leaves the tags alone; an empty list clears them. A form that does not show tags must
/// not silently strip the ones the chip editor put there.
/// </param>
/// <remarks>
/// Deliberately cannot change the KVKK consent flag — that goes through
/// <c>SetMarketingConsentCommand</c>, so its timestamp always records when consent was actually
/// given rather than when someone last corrected an address.
///
/// <para><b>The role changes only for those who may see cost, and never back to a customer once goods
/// have been bought from the card</b> — see <see cref="CustomerErrors.RoleIsSupervised"/> and
/// <see cref="CustomerErrors.RoleLockedByPurchases"/>.</para>
/// </remarks>
public sealed record UpdateCustomerCommand(
    int Id,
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
    IReadOnlyList<int>? TagIds
) : ICommand, ITenantScoped, ICustomerCardFields;

internal sealed class UpdateCustomerCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<UpdateCustomerCommand>
{
    public async Task<Result> Handle(UpdateCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = await context
            .Customers.VisibleTo(currentUser)
            .Include(c => c.TagLinks)
            .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

        if (customer is null)
            return Result.Failure(CustomerErrors.NotFound(request.Id));

        var roleChange = await CheckRoleChangeAsync(customer, request.Role, cancellationToken);
        if (roleChange.IsFailure)
            return roleChange;

        if (!CustomerPhoneNumber.TryNormalize(request.PhoneNumber, out var phoneNumber))
            return Result.Failure(CustomerErrors.PhoneInvalid);

        if (
            phoneNumber is not null
            && phoneNumber != customer.PhoneNumber
            && await context.Customers.AnyAsync(c => c.Id != request.Id && c.PhoneNumber == phoneNumber, cancellationToken)
        )
        {
            return Result.Failure(CustomerErrors.PhoneAlreadyExists(phoneNumber));
        }

        customer.FullName = request.FullName.Trim();
        customer.Type = request.Type;
        customer.Role = request.Role;
        customer.PhoneNumber = phoneNumber;
        customer.Email = request.Email?.Trim();
        customer.NationalId = request.NationalId?.Trim();
        customer.TaxNumber = request.TaxNumber?.Trim();
        customer.TaxOffice = request.TaxOffice?.Trim();
        customer.Address = request.Address?.Trim();
        customer.City = request.City?.Trim();
        customer.Notes = request.Notes?.Trim();

        var tagsApplied = await CustomerTagAssignment.ApplyAsync(context, customer, request.TagIds, cancellationToken);
        if (tagsApplied.IsFailure)
            return tagsApplied;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>Whether this user may move the card to <paramref name="role"/>. An unchanged role always passes.</summary>
    /// <remarks>
    /// Asked on any change, not only towards a supplier: a seller edits the customers they can see, and
    /// the form they save sends the role it loaded. Only a change is theirs to be refused.
    /// </remarks>
    private async Task<Result> CheckRoleChangeAsync(
        Customer customer,
        CounterpartyRole role,
        CancellationToken cancellationToken
    )
    {
        if (role == customer.Role)
            return Result.Success();

        if (!currentUser.CanSeeProductCost)
            return Result.Failure(CustomerErrors.RoleIsSupervised);

        // Between the two supplier roles nothing is published. Back to a customer, the statement is.
        var boughtFrom =
            role is CounterpartyRole.Customer
            && await context.StockPurchases.AnyAsync(p => p.CustomerId == customer.Id, cancellationToken);

        return boughtFrom ? Result.Failure(CustomerErrors.RoleLockedByPurchases) : Result.Success();
    }
}
