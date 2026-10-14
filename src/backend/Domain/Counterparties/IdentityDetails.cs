namespace KuyumSmart.Domain.Counterparties;

/// <summary>What Tedbirler Yön. md. 6/1 asks of a person beyond the card's name, number, address and phone.</summary>
/// <remarks>Empty until the person's first identification: a sale under the threshold asks for none of it.</remarks>
public sealed record IdentityDetails
{
    public DateOnly? BirthDate { get; init; }

    /// <summary>Not a Turkish citizen: no TCKN is required, a birth place is.</summary>
    public bool IsForeignNational { get; init; }

    /// <summary>As the document says it, for a foreigner. A Turkish citizen's is "Türkiye", written on save.</summary>
    public string? Nationality { get; init; }

    public string? BirthPlace { get; init; }

    public IdentityDocumentType? DocumentType { get; init; }

    public string? DocumentNumber { get; init; }

    /// <summary>İş ve meslek — required by md. 6/1.</summary>
    public string? Occupation { get; init; }
}
