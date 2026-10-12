using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.UpdateCounterparty;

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
/// have been bought from the card</b> — see <see cref="CounterpartyErrors.RoleIsSupervised"/> and
/// <see cref="CounterpartyErrors.RoleLockedByPurchases"/>.</para>
/// </remarks>
public sealed record UpdateCounterpartyCommand(
    int Id,
    string FullName,
    CounterpartyType Type,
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
) : ICommand, ITenantScoped, ICounterpartyCardFields;

internal sealed class UpdateCounterpartyCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IComplianceScreening screening,
    ILogger<UpdateCounterpartyCommandHandler> logger
) : ICommandHandler<UpdateCounterpartyCommand>
{
    public async Task<Result> Handle(UpdateCounterpartyCommand request, CancellationToken cancellationToken)
    {
        var counterparty = await context
            .Counterparties.VisibleTo(currentUser)
            .Include(c => c.TagLinks)
            .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

        if (counterparty is null)
            return Result.Failure(CounterpartyErrors.NotFound(request.Id));

        var roleChange = await CheckRoleChangeAsync(counterparty, request.Role, cancellationToken);
        if (roleChange.IsFailure)
            return roleChange;

        if (!CounterpartyPhoneNumber.TryNormalize(request.PhoneNumber, out var phoneNumber))
            return Result.Failure(CounterpartyErrors.PhoneInvalid);

        if (
            phoneNumber is not null
            && phoneNumber != counterparty.PhoneNumber
            && await context.Counterparties.AnyAsync(
                c => c.Id != request.Id && c.PhoneNumber == phoneNumber,
                cancellationToken
            )
        )
        {
            return Result.Failure(CounterpartyErrors.PhoneAlreadyExists(phoneNumber));
        }

        // Who the card is — its name and its numbers — is what the screening reads; nothing else on the form changes it.
        // A box nobody typed in is "" on the form and null on a card that never had one: not a change of who it is.
        var identityChanged =
            counterparty.FullName != request.FullName.Trim()
            || NumberOf(counterparty.NationalId) != NumberOf(request.NationalId)
            || NumberOf(counterparty.TaxNumber) != NumberOf(request.TaxNumber);

        counterparty.FullName = request.FullName.Trim();
        counterparty.Type = request.Type;
        counterparty.Role = request.Role;
        counterparty.PhoneNumber = phoneNumber;
        counterparty.Email = request.Email?.Trim();
        counterparty.NationalId = request.NationalId?.Trim();
        counterparty.TaxNumber = request.TaxNumber?.Trim();
        counterparty.TaxOffice = request.TaxOffice?.Trim();
        counterparty.Address = request.Address?.Trim();
        counterparty.City = request.City?.Trim();
        counterparty.Notes = request.Notes?.Trim();

        var tagsApplied = await CounterpartyTagAssignment.ApplyAsync(
            context,
            counterparty,
            request.TagIds,
            cancellationToken
        );
        if (tagsApplied.IsFailure)
            return tagsApplied;

        await context.SaveChangesAsync(cancellationToken);

        if (identityChanged)
            await CardScreening.ScreenQuietlyAsync(
                screening,
                logger,
                currentUser.TenantId!.Value,
                counterparty.Id,
                cancellationToken
            );

        return Result.Success();
    }

    private static string? NumberOf(string? raw) => string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();

    /// <summary>Whether this user may move the card to <paramref name="role"/>. An unchanged role always passes.</summary>
    /// <remarks>
    /// Asked on any change, not only towards a supplier: a seller edits the customers they can see, and
    /// the form they save sends the role it loaded. Only a change is theirs to be refused.
    /// </remarks>
    private async Task<Result> CheckRoleChangeAsync(
        Counterparty counterparty,
        CounterpartyRole role,
        CancellationToken cancellationToken
    )
    {
        if (role == counterparty.Role)
            return Result.Success();

        if (!currentUser.CanSeeProductCost)
            return Result.Failure(CounterpartyErrors.RoleIsSupervised);

        // Between the two supplier roles nothing is published. Back to a customer, the statement is.
        var boughtFrom =
            role is CounterpartyRole.Customer
            && await context.StockPurchases.AnyAsync(p => p.CounterpartyId == counterparty.Id, cancellationToken);

        return boughtFrom ? Result.Failure(CounterpartyErrors.RoleLockedByPurchases) : Result.Success();
    }
}
