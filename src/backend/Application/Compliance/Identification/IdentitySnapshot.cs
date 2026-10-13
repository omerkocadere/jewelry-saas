using System.Text.Json;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Identification;

/// <summary>The identity fields of a card as they were checked — what an <c>IdentityVerification</c> keeps as its snapshot.</summary>
public sealed record IdentitySnapshot(
    CounterpartyType Type,
    string FullName,
    string? NationalId,
    string? TaxNumber,
    string? TaxOffice,
    string? Address,
    string? City,
    string? PhoneNumber,
    string? TradeRegistryNumber,
    string? ActivitySubject,
    IdentityDetails Identity,
    RepresentativeIdentity Representative
)
{
    /// <summary>The card as it was checked: every field of it after a typed form, and — after a handwritten one — only what
    /// was typed (the name, the number, whether the person is a foreigner). The rest of what the card holds was not looked at,
    /// and a record of "the card as checked" must not say that it was.</summary>
    public static string Of(Counterparty card, IdentificationMethod method) =>
        JsonSerializer.Serialize(
            method == IdentificationMethod.HandwrittenForm
                ? new IdentitySnapshot(
                    card.Type,
                    card.FullName,
                    card.NationalId,
                    card.TaxNumber,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    new IdentityDetails { IsForeignNational = card.Identity.IsForeignNational },
                    new RepresentativeIdentity()
                )
                : new IdentitySnapshot(
                    card.Type,
                    card.FullName,
                    card.NationalId,
                    card.TaxNumber,
                    card.TaxOffice,
                    card.Address,
                    card.City,
                    card.PhoneNumber,
                    card.TradeRegistryNumber,
                    card.ActivitySubject,
                    card.Identity,
                    card.Representative
                ),
            JsonSerializerOptions.Web
        );
}
