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
            method == IdentificationMethod.HandwrittenForm ? Handwritten(card) : From(card),
            JsonSerializerOptions.Web
        );

    /// <summary>What a handwritten form typed: the name, whether the person is a foreigner, and the one number the form asked
    /// for — a person's TC, a company's tax number. The other number on the card was not typed, so it is not kept.</summary>
    private static IdentitySnapshot Handwritten(Counterparty card)
    {
        var corporate = card.Type == CounterpartyType.Corporate;
        return new IdentitySnapshot(
            card.Type,
            card.FullName,
            NationalId: corporate ? null : card.NationalId,
            TaxNumber: corporate ? card.TaxNumber : null,
            null,
            null,
            null,
            null,
            null,
            null,
            new IdentityDetails { IsForeignNational = card.Identity.IsForeignNational },
            new RepresentativeIdentity()
        );
    }

    /// <summary>Every identity field the card holds now.</summary>
    public static IdentitySnapshot From(Counterparty card) =>
        new(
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
        );

    /// <summary>What <see cref="Of"/> kept, read back.</summary>
    public static IdentitySnapshot Read(string snapshot) =>
        JsonSerializer.Deserialize<IdentitySnapshot>(snapshot, JsonSerializerOptions.Web)
        ?? throw new InvalidOperationException("An identification's snapshot is empty.");
}
