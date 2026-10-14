using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class IdentityNumbersTests
{
    // Row 2019 of MASAK's list on 2026-10-12: the T.C. number and the tax number written as one run of digits. Twelve
    // domestic freezes are published this way; both halves pass their official check digits.
    private const string Glued = "113396573080680564895";
    private const string Tckn = "11339657308";
    private const string Vkn = "0680564895";

    [Fact]
    public void ATcknAndAVknWrittenAsOneRun_AreBothRead()
    {
        var numbers = IdentityNumbers.In($"{Glued} (T.C. / VKN)");

        Assert.Equivalent(new[] { Tckn, Vkn }, numbers);
    }

    [Theory]
    [InlineData("Çin 653225197110100533 (Çin ulusal kimlik kartı numarası)")] // 18 digits: no way to cut it into 10s and 11s
    [InlineData("pasaport 1234567890123")] // 13 digits
    [InlineData("113396573080680564896")] // the glued run with a wrong last digit: the check digit refuses it
    public void ADigitRunThatIsNotWholeTurkishNumbers_IsLeftAlone(string text) =>
        Assert.Empty(IdentityNumbers.In(text));

    [Fact]
    public void ALoneTenOrElevenDigitRun_IsStillTaken_WithoutACheckDigit()
    {
        // As before: a number that stands alone is the entry's own claim, checksum or not.
        Assert.Equivalent(new[] { "12345678901", "0471903308" }, IdentityNumbers.In("12345678901/0471903308"));
    }

    [Fact]
    public void AGluedEntry_IsMatchedByEitherNumber()
    {
        var entry = new FreezeListEntry
        {
            SourceNumber = 2019,
            Section = FreezeListSection.Domestic,
            FullName = "ÖRNEK KİŞİ",
            IdentityText = Glued,
            BirthDate = "1970",
        };
        var index = new FreezeListIndex(1, [entry]);

        Assert.Single(index.Match(new CardIdentity("Başka Ad", Tckn, null)));
        Assert.Single(index.Match(new CardIdentity("Başka Ad", null, Vkn)));
    }
}
