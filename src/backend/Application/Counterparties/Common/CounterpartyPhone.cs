using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Common;

/// <summary>The one check a card's phone number passes on a write: a real number, and not another live card's.</summary>
/// <remarks>The counter finds a returning customer by phone, so two live cards may not share one. A deleted card keeps
/// its number and is not counted — the filtered unique index ignores it too — or a tenant could never re-add a customer it
/// once removed. Asked by the card's creation and edit, and by the identification, which saves a card's fields too.</remarks>
internal static class CounterpartyPhone
{
    /// <returns>The number in its stored form — <c>null</c> for none — or why it cannot be saved.</returns>
    public static async Task<Result<string?>> CheckAsync(
        IApplicationDbContext context,
        int counterpartyId,
        string? current,
        string? typed,
        CancellationToken cancellationToken
    )
    {
        if (!CounterpartyPhoneNumber.TryNormalize(typed, out var phoneNumber))
            return Result.Failure<string?>(CounterpartyErrors.PhoneInvalid);

        if (
            phoneNumber is not null
            && phoneNumber != current
            && await context.Counterparties.AnyAsync(
                c => c.Id != counterpartyId && c.PhoneNumber == phoneNumber,
                cancellationToken
            )
        )
        {
            return Result.Failure<string?>(CounterpartyErrors.PhoneAlreadyExists(phoneNumber));
        }

        return Result.Success(phoneNumber);
    }
}
