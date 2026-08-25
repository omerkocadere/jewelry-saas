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
/// </remarks>
public sealed record UpdateCustomerCommand(
    int Id,
    string FullName,
    CustomerType Type,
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

internal sealed class UpdateCustomerCommandHandler(IApplicationDbContext context)
    : ICommandHandler<UpdateCustomerCommand>
{
    public async Task<Result> Handle(UpdateCustomerCommand request, CancellationToken cancellationToken)
    {
        var customer = await context
            .Customers.Include(c => c.TagLinks)
            .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

        if (customer is null)
            return Result.Failure(CustomerErrors.NotFound(request.Id));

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
}
