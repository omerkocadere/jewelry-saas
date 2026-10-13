using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Identification;

/// <summary>One line of a card's identification records: when, how, by whom, and what it was used for.</summary>
/// <remarks>Used for nothing yet, when neither id is set — a verification taken for a customer who walked off.</remarks>
public sealed record VerificationListItemDto(
    int Id,
    DateTimeOffset VerifiedAt,
    string VerifiedByFullName,
    IdentificationMethod Method,
    int? SaleDocumentId,
    string? SaleDocumentNo,
    int? CurrentAccountEntryId
);

/// <summary>One identification as it was kept: the identity as it was checked that day, and what it was checked with.</summary>
/// <remarks>The signed form or signature, and the ID document's photos when the counter took them, are files of their own
/// (the content types say what kind, and a document type is <c>null</c> when that photo was not taken); none is in here.</remarks>
public sealed record VerificationDto(
    int Id,
    DateTimeOffset VerifiedAt,
    string VerifiedByFullName,
    IdentificationMethod Method,
    string DisclosureVersion,
    int? SaleDocumentId,
    string? SaleDocumentNo,
    int? CurrentAccountEntryId,
    string EvidenceContentType,
    string? DocumentFrontContentType,
    string? DocumentBackContentType,
    CounterpartyIdentityDto Identity
);

/// <summary>One of an identification's kept files, as the file a person can open or hand over.</summary>
public sealed record VerificationFileContent(byte[] Content, string ContentType, string FileName);
