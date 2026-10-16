using KuyumSmart.Application.OrderTracking.Places;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// A customer's WhatsApp message, split into the order's fields on this server: the phone however spaced, a province only
/// if it is one of the 81, a district only if it is that province's, a neighbourhood never taken for a district.
/// </summary>
public class AddressParserTests
{
    [Fact]
    public void TheWholeList_IsTurkeys81ProvincesAnd973Districts()
    {
        Assert.Equal(81, TurkeyPlaces.Cities.Count);
        Assert.Equal(973, TurkeyPlaces.Cities.Sum(c => c.Districts.Count));
    }

    [Theory]
    [InlineData("istanbul", "AVCILAR", "Avcılar")]
    [InlineData("İSTANBUL", "avcılar", "Avcılar")]
    [InlineData("Ankara", "Yenimahalle", "Yenimahalle")]
    public void ADistrict_IsFoundInItsProvince_HoweverSpelled(string city, string district, string canonical) =>
        Assert.Equal(canonical, TurkeyPlaces.FindDistrict(city, district));

    /// <summary>The meeting's own example: "Avcılar" filed under Ankara is the mistake the panel must not allow.</summary>
    [Fact]
    public void ADistrictOfAnotherProvince_IsNotFound() => Assert.Null(TurkeyPlaces.FindDistrict("Ankara", "Avcılar"));

    [Fact]
    public void AMessageOnSeveralLines_IsSplitIntoEveryField()
    {
        var parsed = AddressParser.Parse(
            "Ayşe Yılmaz\n0532 123 45 67\nMerkez Mah. Fırın Sok. No:5 D:3\nAvcılar / İstanbul"
        );

        Assert.Equal("Ayşe Yılmaz", parsed.Name);
        Assert.Equal("+905321234567", parsed.Phone);
        Assert.Equal("İstanbul", parsed.City);
        Assert.Equal("Avcılar", parsed.District);
        Assert.Equal("Merkez Mah. Fırın Sok. No:5 D:3", parsed.AddressLine);
        Assert.Empty(parsed.Warnings);
    }

    /// <summary>One line, the phone in the middle, the province last — the way most messages arrive.</summary>
    [Fact]
    public void AMessageOnOneLine_IsSplitToo()
    {
        var parsed = AddressParser.Parse("Mehmet Demir 0555 111 22 33 Atatürk Cad. No 12 Keçiören Ankara");

        Assert.Equal("Mehmet Demir", parsed.Name);
        Assert.Equal("+905551112233", parsed.Phone);
        Assert.Equal("Ankara", parsed.City);
        Assert.Equal("Keçiören", parsed.District);
        Assert.Equal("Atatürk Cad. No 12", parsed.AddressLine);
    }

    /// <summary>
    /// The example from the meeting: "Yenimahalle" is a district in Ankara, but in Tekirdağ it is a neighbourhood of
    /// Malkara. The province decides.
    /// </summary>
    [Fact]
    public void ADistrictName_FromAnotherProvince_StaysInTheAddress()
    {
        var parsed = AddressParser.Parse("Tekirdağ Malkara Yenimahalle Sardunya Sokak");

        Assert.Equal("Tekirdağ", parsed.City);
        Assert.Equal("Malkara", parsed.District);
        Assert.Contains("Yenimahalle Sardunya Sokak", parsed.AddressLine);
    }

    [Fact]
    public void ANeighbourhood_IsNeverTakenForTheDistrict()
    {
        var parsed = AddressParser.Parse("Yenimahalle Mah. 12. Sokak No 4 Ankara");

        Assert.Equal("Ankara", parsed.City);
        Assert.Null(parsed.District);
        Assert.Contains(AddressWarning.DistrictMissing, parsed.Warnings);
    }

    [Fact]
    public void ADistrictWithoutItsProvince_GivesTheProvince_WhenOnlyOneHasIt()
    {
        var parsed = AddressParser.Parse("Fatma Kaya\nÇınar sk. no 7 Avcılar");

        Assert.Equal("İstanbul", parsed.City);
        Assert.Equal("Avcılar", parsed.District);
    }

    [Fact]
    public void ADistrictManyProvincesHave_AsksWhichOne()
    {
        var parsed = AddressParser.Parse("Fatma Kaya\nÇınar sk. no 7 Merkez");

        Assert.Null(parsed.City);
        Assert.Equal("Merkez", parsed.District);
        Assert.True(parsed.CityCandidates.Count > 10);
        Assert.Contains(AddressWarning.CityAmbiguous, parsed.Warnings);
    }

    [Theory]
    [InlineData("+90 (532) 111 22 33", "+905321112233")]
    [InlineData("905321112233", "+905321112233")]
    [InlineData("0532-111-22-33", "+905321112233")]
    [InlineData("5321112233", "+905321112233")]
    [InlineData("0212 111 22 33", "+902121112233")]
    [InlineData("12345", null)]
    [InlineData("0012345678", null)]
    public void ATurkishNumber_IsWrittenOneWay_TheAppsE164(string typed, string? normalized) =>
        Assert.Equal(normalized, AddressParser.NormalizePhone(typed));

    [Fact]
    public void Labels_AreDroppedFromWhatFollowsThem()
    {
        var parsed = AddressParser.Parse(
            "Ad Soyad: Zeynep Ak\nTel: 0533 222 33 44\nAdres: Gül sk. no 3 Kadıköy İstanbul"
        );

        Assert.Equal("Zeynep Ak", parsed.Name);
        Assert.Equal("+905332223344", parsed.Phone);
        Assert.Equal("Kadıköy", parsed.District);
        Assert.Equal("Gül sk. no 3", parsed.AddressLine);
    }

    [Fact]
    public void AMessageWithNothingToTake_SaysWhatIsMissing()
    {
        var parsed = AddressParser.Parse("merhaba");

        Assert.Contains(AddressWarning.NameMissing, parsed.Warnings);
        Assert.Contains(AddressWarning.PhoneMissing, parsed.Warnings);
        Assert.Contains(AddressWarning.CityMissing, parsed.Warnings);
    }
}
