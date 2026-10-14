namespace KuyumSmart.Domain.Counterparties;

/// <summary>The document an identity was checked against (Tedbirler Yön. md. 6/2). Stored as int; only appended.</summary>
/// <remarks>A Turkish citizen: nüfus cüzdanı / kimlik kartı, sürücü belgesi or passport. A foreigner: passport or ikamet belgesi.</remarks>
public enum IdentityDocumentType
{
    NationalIdCard = 1,
    DriversLicence = 2,
    Passport = 3,
    ResidencePermit = 4,
}
