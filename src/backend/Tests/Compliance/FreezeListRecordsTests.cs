using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class FreezeListRecordsTests
{
    private static FreezeListRecord Record(int number, string? sanction, string? name = "A B") =>
        new(number, name, null, null, null, sanction, null, null, null, null, null, null, null);

    [Theory]
    [InlineData(
        "BMGK Yaptırımları Kapsamında (6415 sayılı kanun 5. Maddesine istinaden)",
        FreezeListSection.UnSecurityCouncil
    )]
    [InlineData("Yabancı ülke talebi (6415 sayılı kanun 6. Maddesine istinaden)", FreezeListSection.ForeignRequest)]
    [InlineData("İç Dondurma (6415 sayılı kanun 7. Maddesine istinaden)", FreezeListSection.Domestic)]
    [InlineData("7262 Sayılı Kanun Kapsamında", FreezeListSection.WeaponsOfMassDestruction)]
    public void TheFourPublishedSanctionTypes_AreTheFourSections(string published, FreezeListSection expected) =>
        Assert.Equal(expected, FreezeListRecords.SectionOf(published));

    [Fact]
    public void AnUnknownSanctionType_RefusesTheWholeList()
    {
        var error = Assert.Throws<FreezeListFormatException>(() =>
            FreezeListRecords.ToEntries([Record(1, "İç Dondurma"), Record(2, "Yeni bir tür")])
        );
        Assert.Contains("2", error.Message);
    }

    [Fact]
    public void AnEmptyList_IsRefused() =>
        Assert.Throws<FreezeListFormatException>(() => FreezeListRecords.ToEntries([]));

    [Fact]
    public void ARowWithoutAName_IsRefused() =>
        Assert.Throws<FreezeListFormatException>(() =>
            FreezeListRecords.ToEntries([Record(1, "İç Dondurma", name: " ")])
        );

    [Fact]
    public void ARepeatedRowNumber_IsRefused() =>
        Assert.Throws<FreezeListFormatException>(() =>
            FreezeListRecords.ToEntries([Record(1, "İç Dondurma"), Record(1, "İç Dondurma")])
        );

    [Fact]
    public void BlankFields_AreStoredAsNull_AndTheRestTrimmed()
    {
        var entry = Assert.Single(
            FreezeListRecords.ToEntries([
                new(
                    9,
                    "  AHMET ÖRNEK ",
                    "  ",
                    "TÜRKİYE",
                    "",
                    "İç Dondurma",
                    "",
                    "",
                    " 1966 ",
                    "",
                    "BİLİNMİYOR",
                    "2021-02-24 / 31405",
                    ""
                ),
            ])
        );
        Assert.Equal("AHMET ÖRNEK", entry.FullName);
        Assert.Null(entry.IdentityText);
        Assert.Null(entry.OtherNationality);
        Assert.Equal("1966", entry.BirthDate);
        Assert.Equal(FreezeListSection.Domestic, entry.Section);
    }
}
