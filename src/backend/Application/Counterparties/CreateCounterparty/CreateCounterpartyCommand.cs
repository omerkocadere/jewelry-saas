using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Application.Counterparties.CreateCounterparty;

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
public sealed record CreateCounterpartyCommand(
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
    bool MarketingConsent,
    IReadOnlyList<int>? TagIds
) : ICommand<int>, ITenantScoped, ICounterpartyCardFields;

internal sealed class CreateCounterpartyCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IComplianceScreening screening,
    ILogger<CreateCounterpartyCommandHandler> logger
) : ICommandHandler<CreateCounterpartyCommand, int>
{
    public async Task<Result<int>> Handle(CreateCounterpartyCommand request, CancellationToken cancellationToken)
    {
        // The endpoint admits the counter, which adds the customer in front of it. A supplier's card
        // is not the counter's to make — see CounterpartyAccess.
        if (!CounterpartyAccess.MayAssign(currentUser, request.Role))
            return Result.Failure<int>(CounterpartyErrors.RoleIsSupervised);

        // Two saves: the account needs the customer's IDENTITY id, and a customer without an account
        // is a card the POS cannot check a limit against.
        var created = await context.ExecuteInTransactionAsync(
            async ct =>
            {
                if (!CounterpartyPhoneNumber.TryNormalize(request.PhoneNumber, out var phoneNumber))
                    return Result.Failure<int>(CounterpartyErrors.PhoneInvalid);

                if (phoneNumber is not null && await PhoneTakenAsync(phoneNumber, ct))
                    return Result.Failure<int>(CounterpartyErrors.PhoneAlreadyExists(phoneNumber));

                var counterparty = new Counterparty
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

                var tagsApplied = await CounterpartyTagAssignment.ApplyAsync(context, counterparty, request.TagIds, ct);
                if (tagsApplied.IsFailure)
                    return Result.Failure<int>(tagsApplied.Error);

                context.Counterparties.Add(counterparty);
                await context.SaveChangesAsync(ct);

                context.CurrentAccounts.Add(CurrentAccount.Open(counterparty.Id));
                await context.SaveChangesAsync(ct);

                return Result.Success(counterparty.Id);
            },
            cancellationToken
        );

        if (created.IsSuccess)
            await CardScreening.ScreenQuietlyAsync(
                screening,
                logger,
                currentUser.TenantId!.Value,
                created.Value,
                cancellationToken
            );

        return created;
    }

    /// <summary>
    /// Deleted cards keep their number, so the filtered unique index ignores them — and so must this,
    /// or a shop could never re-add a customer it once removed.
    /// </summary>
    private Task<bool> PhoneTakenAsync(string phoneNumber, CancellationToken ct) =>
        context.Counterparties.AnyAsync(c => c.PhoneNumber == phoneNumber, ct);
}
