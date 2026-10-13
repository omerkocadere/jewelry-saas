using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Identification;

public enum IdentityProblemKind
{
    Missing,
    NotATurkishIdNumber,
    NotATaxNumber,
    DocumentNotAccepted,
}

public sealed record IdentityProblem(string Field, IdentityProblemKind Kind);

/// <summary>What a card still lacks before it can be identified (Tedbirler Yön. md. 6/1, 7/1).</summary>
/// <remarks>
/// <para>A person: name, TCKN (a Turkish citizen) or nationality and birth place (a foreigner), birth date, the
/// document's type and number, address, occupation. Phone and e-mail are "varsa" — not required.</para>
/// <para>A company: title, VKN, tax office, ticaret sicil no, faaliyet konusu, address, phone — and the representative as a
/// person.</para>
/// <para>Field names are the command's C# paths, so the problems land on the right boxes.</para>
/// </remarks>
public static class IdentityRequirements
{
    private static readonly IdentityDocumentType[] Citizen =
    [
        IdentityDocumentType.NationalIdCard,
        IdentityDocumentType.DriversLicence,
        IdentityDocumentType.Passport,
    ];

    private static readonly IdentityDocumentType[] Foreigner =
    [
        IdentityDocumentType.Passport,
        IdentityDocumentType.ResidencePermit,
    ];

    public static IReadOnlyList<IdentityProblem> Problems(Counterparty card, IdentificationMethod method)
    {
        var problems = new List<IdentityProblem>();
        if (method == IdentificationMethod.HandwrittenForm)
        {
            // The form in the photo carries the rest (md. 6/2: an image of the information in place of recording it).
            // The name and the number are typed because the freeze-list check reads them; it cannot read handwriting.
            Require(problems, "FullName", card.FullName);
            if (card.Type == CounterpartyType.Corporate)
                TaxNumber(problems, card.TaxNumber);
            else if (!card.Identity.IsForeignNational)
                NationalId(problems, string.Empty, card.NationalId);
            return problems;
        }

        if (card.Type == CounterpartyType.Corporate)
        {
            Require(problems, "FullName", card.FullName);
            TaxNumber(problems, card.TaxNumber);
            Require(problems, "TaxOffice", card.TaxOffice);
            Require(problems, "TradeRegistryNumber", card.TradeRegistryNumber);
            Require(problems, "ActivitySubject", card.ActivitySubject);
            Require(problems, "Address", card.Address);
            Require(problems, "PhoneNumber", card.PhoneNumber);
            Person(
                problems,
                "Representative.",
                card.Representative.FullName,
                card.Representative.NationalId,
                card.Representative.Address,
                card.Representative.Details
            );
        }
        else
        {
            Person(problems, string.Empty, card.FullName, card.NationalId, card.Address, card.Identity);
        }

        return problems;
    }

    private static void Person(
        List<IdentityProblem> problems,
        string prefix,
        string? fullName,
        string? nationalId,
        string? address,
        IdentityDetails details
    )
    {
        Require(problems, prefix + "FullName", fullName);
        Require(problems, prefix + "Address", address);

        if (details.IsForeignNational)
        {
            Require(problems, prefix + "Details.Nationality", details.Nationality);
            Require(problems, prefix + "Details.BirthPlace", details.BirthPlace);
        }
        else
        {
            NationalId(problems, prefix, nationalId);
        }

        if (details.BirthDate is null)
            problems.Add(new(prefix + "Details.BirthDate", IdentityProblemKind.Missing));

        if (details.DocumentType is not { } document)
            problems.Add(new(prefix + "Details.DocumentType", IdentityProblemKind.Missing));
        else if (!(details.IsForeignNational ? Foreigner : Citizen).Contains(document))
            problems.Add(new(prefix + "Details.DocumentType", IdentityProblemKind.DocumentNotAccepted));

        Require(problems, prefix + "Details.DocumentNumber", details.DocumentNumber);
        Require(problems, prefix + "Details.Occupation", details.Occupation);
    }

    private static void NationalId(List<IdentityProblem> problems, string prefix, string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(nationalId))
            problems.Add(new(prefix + "NationalId", IdentityProblemKind.Missing));
        else if (!TurkishIdNumber.IsValid(nationalId))
            problems.Add(new(prefix + "NationalId", IdentityProblemKind.NotATurkishIdNumber));
    }

    /// <summary>A VKN — or the TCKN a sole proprietor is taxed under. A mistyped one would slip past the freeze-list check
    /// that reads it, which matches by number.</summary>
    private static void TaxNumber(List<IdentityProblem> problems, string? taxNumber)
    {
        if (string.IsNullOrWhiteSpace(taxNumber))
            problems.Add(new("TaxNumber", IdentityProblemKind.Missing));
        else if (!TurkishIdNumber.IsValidTaxNumber(taxNumber.Trim()))
            problems.Add(new("TaxNumber", IdentityProblemKind.NotATaxNumber));
    }

    private static void Require(List<IdentityProblem> problems, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            problems.Add(new(field, IdentityProblemKind.Missing));
    }
}
