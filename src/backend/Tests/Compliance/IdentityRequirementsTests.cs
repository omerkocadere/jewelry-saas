using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Compliance;

public class IdentityRequirementsTests
{
    private static Counterparty CompletePerson() =>
        new()
        {
            FullName = "Ahmet Örnek",
            Type = CounterpartyType.Individual,
            NationalId = "12345678950",
            Address = "Kapalıçarşı 1",
            Identity = new IdentityDetails
            {
                BirthDate = new DateOnly(1980, 1, 1),
                DocumentType = IdentityDocumentType.NationalIdCard,
                DocumentNumber = "A12B34567",
                Occupation = "Esnaf",
            },
        };

    private static Counterparty CompleteCompany() =>
        new()
        {
            FullName = "Örnek Kuyumculuk Ltd. Şti.",
            Type = CounterpartyType.Corporate,
            TaxNumber = "1234567890",
            TaxOffice = "Beyazıt",
            Address = "Kapalıçarşı 2",
            PhoneNumber = "+905551112233",
            TradeRegistryNumber = "123456",
            ActivitySubject = "Kuyumculuk",
            Representative = new RepresentativeIdentity
            {
                FullName = "Ayşe Temsilci",
                NationalId = "10000000146",
                Address = "Fatih",
                Details = CompletePerson().Identity,
            },
        };

    private const IdentificationMethod Typed = IdentificationMethod.SignedOnScreen;

    [Fact]
    public void ACompletePerson_HasNoProblems() => Assert.Empty(IdentityRequirements.Problems(CompletePerson(), Typed));

    [Fact]
    public void ACompleteCompany_HasNoProblems() =>
        Assert.Empty(IdentityRequirements.Problems(CompleteCompany(), Typed));

    [Fact]
    public void ACompanyWithAMistypedVkn_IsRefusedOnThatBox()
    {
        var company = CompleteCompany();
        company.TaxNumber = "1234567891";

        var problem = Assert.Single(IdentityRequirements.Problems(company, Typed));

        Assert.Equal(("TaxNumber", IdentityProblemKind.NotATaxNumber), (problem.Field, problem.Kind));
    }

    [Fact]
    public void ASoleProprietor_MayGiveTheTcknTheyAreTaxedUnder()
    {
        var company = CompleteCompany();
        company.TaxNumber = "12345678950";

        Assert.Empty(IdentityRequirements.Problems(company, Typed));
    }

    [Fact]
    public void AHandwrittenFormOfACompany_ChecksTheVknToo()
    {
        var company = new Counterparty
        {
            FullName = "Örnek Ltd.",
            Type = CounterpartyType.Corporate,
            TaxNumber = "1234567891",
        };

        var problem = Assert.Single(IdentityRequirements.Problems(company, IdentificationMethod.HandwrittenForm));

        Assert.Equal(("TaxNumber", IdentityProblemKind.NotATaxNumber), (problem.Field, problem.Kind));
    }

    [Fact]
    public void AHandwrittenForm_NeedsOnlyTheNameAndTheNumberTyped()
    {
        var person = new Counterparty
        {
            FullName = "Ahmet Örnek",
            Type = CounterpartyType.Individual,
            NationalId = "12345678950",
        };
        var company = new Counterparty
        {
            FullName = "Örnek Ltd.",
            Type = CounterpartyType.Corporate,
            TaxNumber = "1234567890",
        };

        Assert.Empty(IdentityRequirements.Problems(person, IdentificationMethod.HandwrittenForm));
        Assert.Empty(IdentityRequirements.Problems(company, IdentificationMethod.HandwrittenForm));
        Assert.Equal(
            "NationalId",
            Assert
                .Single(
                    IdentityRequirements.Problems(
                        new Counterparty { FullName = "A B", Type = CounterpartyType.Individual },
                        IdentificationMethod.HandwrittenForm
                    )
                )
                .Field
        );
    }

    [Fact]
    public void AnEmptyPerson_IsMissingEveryRequiredField()
    {
        var fields = IdentityRequirements
            .Problems(new Counterparty { FullName = "A", Type = CounterpartyType.Individual }, Typed)
            .Select(p => p.Field)
            .ToHashSet();

        Assert.Equal(
            [
                "Address",
                "Details.BirthDate",
                "Details.DocumentNumber",
                "Details.DocumentType",
                "Details.Occupation",
                "NationalId",
            ],
            fields.Order()
        );
    }

    [Fact]
    public void AForeigner_NeedsNationalityAndBirthPlace_NotATurkishNumber()
    {
        var foreigner = CompletePerson();
        foreigner.NationalId = null;
        foreigner.Identity = foreigner.Identity with
        {
            IsForeignNational = true,
            DocumentType = IdentityDocumentType.Passport,
        };

        var fields = IdentityRequirements.Problems(foreigner, Typed).Select(p => p.Field).ToHashSet();

        Assert.Equal(["Details.BirthPlace", "Details.Nationality"], fields.Order());
    }

    [Fact]
    public void ATurkishCitizen_CannotShowAResidencePermit()
    {
        var person = CompletePerson();
        person.Identity = person.Identity with { DocumentType = IdentityDocumentType.ResidencePermit };

        var problem = Assert.Single(IdentityRequirements.Problems(person, Typed));
        Assert.Equal(("Details.DocumentType", IdentityProblemKind.DocumentNotAccepted), (problem.Field, problem.Kind));
    }

    [Fact]
    public void AWrongTurkishNumber_IsNamed()
    {
        var person = CompletePerson();
        person.NationalId = "12345678901";

        var problem = Assert.Single(IdentityRequirements.Problems(person, Typed));
        Assert.Equal(("NationalId", IdentityProblemKind.NotATurkishIdNumber), (problem.Field, problem.Kind));
    }

    [Fact]
    public void ACompanyWithoutARepresentative_IsMissingTheirFields()
    {
        var company = CompleteCompany();
        company.Representative = new RepresentativeIdentity();

        var fields = IdentityRequirements.Problems(company, Typed).Select(p => p.Field).ToHashSet();

        Assert.Contains("Representative.FullName", fields);
        Assert.Contains("Representative.NationalId", fields);
        Assert.Contains("Representative.Details.BirthDate", fields);
    }
}
