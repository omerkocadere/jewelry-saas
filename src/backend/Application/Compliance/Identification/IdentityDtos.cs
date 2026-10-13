using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Identification;

public sealed record PrivacyNoticeDto(string Version, string Text);

public sealed record IdentityDetailsDto(
    DateOnly? BirthDate,
    bool IsForeignNational,
    string? Nationality,
    string? BirthPlace,
    IdentityDocumentType? DocumentType,
    string? DocumentNumber,
    string? Occupation
);

public sealed record RepresentativeDto(
    string? FullName,
    string? NationalId,
    string? Address,
    IdentityDetailsDto Details
);

/// <summary>A card's identity fields as the identification dialog shows them, and when it was last identified.</summary>
public sealed record CounterpartyIdentityDto(
    int CounterpartyId,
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
    IdentityDetailsDto Details,
    RepresentativeDto Representative,
    DateTimeOffset? LastVerifiedAt
);

/// <summary>The mapping between a card's identity fields and their wire shape — one place, so the read and the write agree.</summary>
internal static class IdentityMapping
{
    public static IdentityDetailsDto ToDto(IdentityDetails details) =>
        new(
            details.BirthDate,
            details.IsForeignNational,
            details.Nationality,
            details.BirthPlace,
            details.DocumentType,
            details.DocumentNumber,
            details.Occupation
        );

    /// <summary>A card's identity — as it stands now or as a verification kept it — in the shape the identity screens read.</summary>
    public static CounterpartyIdentityDto ToDto(
        int counterpartyId,
        IdentitySnapshot identity,
        DateTimeOffset? lastVerifiedAt
    ) =>
        new(
            counterpartyId,
            identity.Type,
            identity.FullName,
            identity.NationalId,
            identity.TaxNumber,
            identity.TaxOffice,
            identity.Address,
            identity.City,
            identity.PhoneNumber,
            identity.TradeRegistryNumber,
            identity.ActivitySubject,
            ToDto(identity.Identity),
            ToDto(identity.Representative),
            lastVerifiedAt
        );

    public static RepresentativeDto ToDto(RepresentativeIdentity representative) =>
        new(representative.FullName, representative.NationalId, representative.Address, ToDto(representative.Details));

    /// <summary>A Turkish citizen's nationality is "Türkiye", written here rather than typed; a foreigner's is as typed.</summary>
    public static IdentityDetails ToDetails(IdentityDetailsDto dto) =>
        new()
        {
            BirthDate = dto.BirthDate,
            IsForeignNational = dto.IsForeignNational,
            Nationality = dto.IsForeignNational ? dto.Nationality.TrimToNull() : "Türkiye",
            BirthPlace = dto.BirthPlace.TrimToNull(),
            DocumentType = dto.DocumentType,
            DocumentNumber = dto.DocumentNumber.TrimToNull(),
            Occupation = dto.Occupation.TrimToNull(),
        };

    public static RepresentativeIdentity ToRepresentative(RepresentativeDto dto) =>
        new()
        {
            FullName = dto.FullName.TrimToNull(),
            NationalId = dto.NationalId.TrimToNull(),
            Address = dto.Address.TrimToNull(),
            Details = ToDetails(dto.Details),
        };
}
