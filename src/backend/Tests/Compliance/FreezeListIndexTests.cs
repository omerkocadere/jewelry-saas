using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class FreezeListIndexTests
{
    private static FreezeListEntry Entry(
        int number,
        string name,
        string? identity = null,
        string? birth = null,
        string? others = null
    ) =>
        new()
        {
            SourceNumber = number,
            Section = FreezeListSection.Domestic,
            FullName = name,
            IdentityText = identity,
            BirthDate = birth,
            OtherNames = others,
        };

    private static FreezeListIndex Index(params FreezeListEntry[] entries) => new(1, entries);

    [Fact]
    public void ACardsNationalId_MatchesTheNumberInTheEntrysIdentityText()
    {
        var index = Index(Entry(1, "AHMET ÖRNEK", identity: "76501031676/0471903308"));

        var hits = index.Match(new CardIdentity("Başka Bir Ad", "76501031676", null));

        var hit = Assert.Single(hits);
        Assert.Equal(1, hit.Entry.SourceNumber);
        Assert.Equal(FreezeListMatchKind.Number, hit.Kind);
    }

    [Fact]
    public void TwoRowsPrintedAlike_AreOneHit()
    {
        // A review is keyed by what the entry says; two hits of one content would open the same review twice.
        var index = Index(
            Entry(1, "AHMET ÖRNEK", identity: "76501031676"),
            Entry(2, "AHMET ÖRNEK", identity: "76501031676")
        );

        Assert.Single(index.Match(new CardIdentity("Ahmet Örnek", "76501031676", null)));
    }

    [Fact]
    public void ACardsTaxNumber_MatchesATenDigitNumberInTheEntry()
    {
        var index = Index(Entry(2, "ÖRNEK LTD", identity: "76501031676/0471903308"));

        Assert.Single(index.Match(new CardIdentity("Örnek Ltd", null, "0471903308")));
    }

    [Fact]
    public void ADigitRunLongerThanElevenDigits_IsNotATurkishNumber()
    {
        var index = Index(Entry(3, "X Y", identity: "Çin 653225197110100533 (Çin ulusal kimlik kartı numarası)"));

        Assert.Empty(index.Match(new CardIdentity("Q W", "65322519711", null)));
    }

    [Fact]
    public void AName_IsComparedOnlyWithEntriesThatCarryNothingElse()
    {
        var index = Index(
            Entry(4, "AHMET ÖRNEK", identity: "12345678901"),
            Entry(5, "AHMET ÖRNEK", birth: "1966"),
            Entry(6, "AHMET ÖRNEK")
        );

        var hit = Assert.Single(index.Match(new CardIdentity("Örnek Ahmet", "99999999999", null)));
        Assert.Equal(6, hit.Entry.SourceNumber);
        Assert.Equal(FreezeListMatchKind.Name, hit.Kind);
    }

    [Fact]
    public void AnotherName_OfANameOnlyEntry_MatchesToo()
    {
        var index = Index(Entry(7, "ABU OMAR KHORASANI", others: "Abas Rashidi; Abbas Rashedi,ABAS RASHEDİ"));

        Assert.Single(index.Match(new CardIdentity("abbas rashedi", null, null)));
    }

    // The three ways MASAK's live list writes other names (12.10.2026), copied from its rows.
    [Theory]
    [InlineData("a) Choe Chun Sikb) Ch’oe Ch’un Sik", "Choe Chun Sik")] // lettered, with no space before the next letter
    [InlineData("a) Amaq News Agency          b) Al Hayat Media Center", "Al Hayat Media Center")] // lettered, with spaces
    [InlineData(
        "GHİLANİ, AHMAD KHALAFAN - <HUSSEİN, MAHAFUDH ABUBAKAR AHMED ABDALLAH> - <KHALFAN, AHMED >",
        "Ahmad Khalafan Ghilani"
    )] // "surname, given" is one name
    [InlineData(
        "GHİLANİ, AHMAD KHALAFAN - <HUSSEİN, MAHAFUDH ABUBAKAR AHMED ABDALLAH> - <KHALFAN, AHMED >",
        "Mahafudh Abubakar Ahmed Abdallah Hussein"
    )] // inside angle brackets
    public void OtherNames_AreReadAsMasakWritesThem(string otherNames, string cardName)
    {
        var index = Index(Entry(14, "SOMEBODY ELSE ENTIRELY", others: otherNames));

        Assert.Single(index.Match(new CardIdentity(cardName, null, null)));
    }

    [Fact]
    public void ASingleWordCardName_IsNeverMatchedByName()
    {
        var index = Index(Entry(8, "VAVENZAINC"), Entry(9, "AHMET"));

        Assert.Empty(index.Match(new CardIdentity("Ahmet", null, null)));
    }

    [Fact]
    public void AnEntryHitByNumberAndName_IsOneHit_ByNumber()
    {
        var index = Index(Entry(10, "AHMET ÖRNEK", identity: "12345678901"));

        var hit = Assert.Single(index.Match(new CardIdentity("Ahmet Örnek", "12345678901", null)));
        Assert.Equal(FreezeListMatchKind.Number, hit.Kind);
    }

    [Fact]
    public void TheFingerprint_ChangesWithAnyPublishedField()
    {
        var before = Entry(11, "AHMET ÖRNEK", birth: "1966");
        var after = Entry(11, "AHMET ÖRNEK", birth: "1967");

        Assert.NotEqual(FreezeListContent.Fingerprint(before), FreezeListContent.Fingerprint(after));
        Assert.Equal(
            FreezeListContent.Fingerprint(before),
            FreezeListContent.Fingerprint(Entry(11, "AHMET ÖRNEK", birth: "1966"))
        );
    }

    [Fact]
    public void TheFingerprint_DoesNotDependOnTheRowNumber()
    {
        // MASAK numbers its rows by position in an alphabetical list: one name added shifts everybody after it.
        // The owner's decision is about the entry's content, so a renumbered entry is the same entry.
        var before = Entry(11, "AHMET ÖRNEK", birth: "1966");
        var renumbered = Entry(12, "AHMET ÖRNEK", birth: "1966");

        Assert.Equal(FreezeListContent.Fingerprint(before), FreezeListContent.Fingerprint(renumbered));
    }

    [Fact]
    public void TheHash_DoesNotDependOnTheOrderTheRowsCameIn()
    {
        var a = Entry(1, "A B");
        var b = Entry(2, "C D");

        Assert.Equal(FreezeListContent.Hash([a, b]), FreezeListContent.Hash([b, a]));
    }

    [Fact]
    public void ACardsFingerprint_ChangesWithItsNameOrNumber()
    {
        var card = new CardIdentity("Ahmet Örnek", "12345678901", null);

        Assert.Equal(card.Fingerprint, new CardIdentity("ÖRNEK AHMET", "12345678901", null).Fingerprint);
        Assert.NotEqual(card.Fingerprint, new CardIdentity("Ahmet Örnek", "12345678902", null).Fingerprint);
        Assert.NotEqual(card.Fingerprint, new CardIdentity("Ahmet Örnekli", "12345678901", null).Fingerprint);
    }

    [Fact]
    public void Search_FindsByNumberOrByAPartOfAName()
    {
        var index = Index(Entry(12, "AHMET ÖRNEK", identity: "12345678901"), Entry(13, "KURDISH RED MOON"));

        Assert.Equal(12, Assert.Single(index.Search("12345678901", 50)).SourceNumber);
        Assert.Equal(13, Assert.Single(index.Search("red moo", 50)).SourceNumber);
    }
}
