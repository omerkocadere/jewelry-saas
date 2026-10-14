namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>One row of MASAK's list as the source read it — every column, as text.</summary>
public sealed record FreezeListRecord(
    int SourceNumber,
    string? Name,
    string? IdentityText,
    string? Nationality,
    string? OtherNationality,
    string? Sanction,
    string? MotherName,
    string? FatherName,
    string? BirthDate,
    string? BirthPlace,
    string? Organization,
    string? Decision,
    string? OtherNames
);
