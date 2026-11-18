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

    /// <summary>Ünal Bey's own message (22.10): WhatsApp writes a number with no-break spaces and direction marks around it.</summary>
    [Fact]
    public void APhoneCopiedFromWhatsApp_IsRead()
    {
        var parsed = AddressParser.Parse(
            "Kemal Aksoy\n\nÇınarlı mahallesi göksu sokak no 58 derince kocaeli\n\n‪+90 537 656 58 40‬"
        );

        Assert.Equal("+905376565840", parsed.Phone);
        Assert.Equal("Kocaeli", parsed.City);
        Assert.Equal("Derince", parsed.District);
        Assert.Equal("Çınarlı mahallesi göksu sokak no 58", parsed.AddressLine);
        Assert.DoesNotContain(AddressWarning.PhoneMissing, parsed.Warnings);
    }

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

    /// <summary>"Ad Soyad :", "Tel No :", "İl:" — a space before the colon, a dotted İ, labels on one line: each still labels.</summary>
    [Theory]
    [InlineData("Ad Soyad : Zeynep Ak\nTel No : 0533 222 33 44\nAçık Adres : Gül sk. no 3 Kadıköy İstanbul")]
    [InlineData("İsim: Zeynep Ak Tel: 0533 222 33 44 Adres: Gül sk. no 3 Kadıköy/İstanbul")]
    [InlineData(
        "Alıcı Adı Soyadı: Zeynep Ak\nCep Tel: 0533 222 33 44\nAdres: Gül sk. no 3\nİlçe: Kadıköy\nİl: İstanbul"
    )]
    [InlineData("ALICI: ZEYNEP AK\nGSM: 0533 222 33 44\nADRES: GÜL SK. NO 3\nİL/İLÇE: İSTANBUL/KADIKÖY")]
    public void Labels_AreReadHoweverTheyAreWritten(string message)
    {
        var parsed = AddressParser.Parse(message);

        Assert.Equal("zeynepak", Folded(parsed.Name));
        Assert.Equal("+905332223344", parsed.Phone);
        Assert.Equal("İstanbul", parsed.City);
        Assert.Equal("Kadıköy", parsed.District);
        Assert.Equal("gulskno3", Folded(parsed.AddressLine));
    }

    /// <summary>A message typed on one line, cut by commas or dashes, the phone wherever it falls.</summary>
    [Theory]
    [InlineData("Ayşe Yılmaz, Merkez mah. Fırın sk. no 5, Avcılar, İstanbul, 0532 123 45 67")]
    [InlineData("Ayşe Yılmaz - 0532 123 45 67 - Merkez mah. Fırın sk. no 5 - Avcılar/İstanbul")]
    [InlineData("Ayşe Yılmaz 0532 123 45 67 Merkez mah. Fırın sk. no 5 Avcılar İstanbul")]
    public void AMessageOnOneLine_IsCutAtItsSeparators(string message)
    {
        var parsed = AddressParser.Parse(message);

        Assert.Equal("Ayşe Yılmaz", parsed.Name);
        Assert.Equal("+905321234567", parsed.Phone);
        Assert.Equal("Avcılar", parsed.District);
        Assert.Equal("merkezmahfirinskno5", Folded(parsed.AddressLine));
    }

    [Fact]
    public void GreetingsAndPaymentLines_AreNobodysAddress()
    {
        var parsed = AddressParser.Parse(
            "Merhaba\nAyşe Yılmaz\n0532 123 45 67\nMerkez mah. Fırın sk. no 5\nAvcılar İstanbul\nKapıda ödeme\nTeşekkürler"
        );

        Assert.Equal("Ayşe Yılmaz", parsed.Name);
        Assert.Equal("Merkez mah. Fırın sk. no 5", parsed.AddressLine);
    }

    /// <summary>The province and the district written first, or the address first and the name and phone last.</summary>
    [Theory]
    [InlineData("Ayşe Yılmaz\n0532 123 45 67\nİstanbul Avcılar Merkez mah. Fırın sk. no 5")]
    [InlineData("Merkez mah. Fırın sk. no 5\nAvcılar/İstanbul\nAyşe Yılmaz\n0532 123 45 67")]
    [InlineData("ayse yilmaz\n0532 123 45 67\nmerkez mah. firin sk. no 5\navcilar istanbul")]
    public void TheOrderOfTheLines_DoesNotMatter(string message)
    {
        var parsed = AddressParser.Parse(message);

        Assert.Equal("ayseyilmaz", Folded(parsed.Name));
        Assert.Equal("İstanbul", parsed.City);
        Assert.Equal("Avcılar", parsed.District);
        Assert.Equal("merkezmahfirinskno5", Folded(parsed.AddressLine));
    }

    /// <summary>The names people use beside the official one.</summary>
    [Theory]
    [InlineData("Şahinbey Antep", "Gaziantep", "Şahinbey")]
    [InlineData("Haliliye Urfa", "Şanlıurfa", "Haliliye")]
    [InlineData("Elbistan K.Maraş", "Kahramanmaraş", "Elbistan")]
    [InlineData("Sandıklı Afyon", "Afyonkarahisar", "Sandıklı")]
    [InlineData("Eyüp İstanbul", "İstanbul", "Eyüpsultan")]
    public void APlace_IsFoundByItsEverydayName(string place, string city, string district)
    {
        var parsed = AddressParser.Parse($"Ayşe Yılmaz\n0532 123 45 67\nGül sk. no 3\n{place}");

        Assert.Equal(city, parsed.City);
        Assert.Equal(district, parsed.District);
    }

    /// <summary>
    /// A place name inside a street, a building or a neighbourhood is not where the parcel goes: the province is the one
    /// named with its district, at the edge of the line.
    /// </summary>
    [Theory]
    [InlineData("Ankara Cd. no 12 Pendik İstanbul", "İstanbul", "Pendik")]
    [InlineData("Bursa Yolu üzeri Aydın Kent Sitesi kat 2 Espiye", "Giresun", "Espiye")]
    [InlineData("Eyüp Sultan Mh. Zafer sk. No:1 Sancaktepe/İstanbul", "İstanbul", "Sancaktepe")]
    [InlineData("Yeni mahalle Atatürk bulvarı no 6 Keçiören Ankara", "Ankara", "Keçiören")]
    public void APlaceInsideAStreetsName_IsNotThePlace(string address, string city, string district)
    {
        var parsed = AddressParser.Parse($"Ayşe Yılmaz\n0532 123 45 67\n{address}");

        Assert.Equal(city, parsed.City);
        Assert.Equal(district, parsed.District);
    }

    /// <summary>A word that is a district only in passing — "çay bahçesi", "bodrum kat" — is never taken for one.</summary>
    [Theory]
    [InlineData("Dilaverbey mah. halabiye sk. no 18 bodrum kat daire 1")]
    [InlineData("Hürriyet cad. köy meydanı aile çay bahçesi karşısı")]
    public void ADistrictWordInTheMiddleOfALine_IsLeftInTheAddress(string address)
    {
        var parsed = AddressParser.Parse($"Ayşe Yılmaz\n0532 123 45 67\n{address}");

        Assert.Null(parsed.City);
        Assert.Null(parsed.District);
        Assert.Contains(AddressWarning.CityMissing, parsed.Warnings);
    }

    /// <summary>
    /// A wrong name is worse than none: a line of places, a tenant, a branch or a site is never taken for the person — and
    /// with no person in the message, the name stays empty for the form to ask.
    /// </summary>
    [Theory]
    [InlineData("0532 123 45 67\nKuşadası / Aydın\nGül sk. no 3")]
    [InlineData("0532 123 45 67\nKargo şubesi iş yeri\nKuşadası / Aydın")]
    [InlineData("0532 123 45 67\nParkpoint cafe anamur\nAnamur / Mersin")]
    [InlineData("0532 123 45 67\nKüçük çekmece İstanbul\nGül sk. no 3")]
    [InlineData("0532 123 45 67\nMuratcık mahalesi\nÇınar / Diyarbakır")]
    public void ALineThatIsNoPerson_IsNeverTheName(string message)
    {
        var parsed = AddressParser.Parse(message);

        Assert.Null(parsed.Name);
        Assert.Contains(AddressWarning.NameMissing, parsed.Warnings);
    }

    /// <summary>A province as a surname, or "Aydın" as a first name, is still a person — and not the province.</summary>
    [Theory]
    [InlineData("Bahar Karaman")]
    [InlineData("Aydın Yılmaz")]
    public void AProvinceInAName_IsStillAName(string name)
    {
        var parsed = AddressParser.Parse($"{name}\n0532 123 45 67\nGül sk. no 3\nTuzla");

        Assert.Equal(name, parsed.Name);
        Assert.Equal("İstanbul", parsed.City);
        Assert.Equal("Tuzla", parsed.District);
    }

    /// <summary>A mobile is the customer's; a landline written into the address (a workplace's) stays there.</summary>
    [Fact]
    public void AMobile_IsTakenOverALandlineInTheAddress()
    {
        var parsed = AddressParser.Parse(
            "Gül sk. no 3 iş yeri tel 0212 444 55 66\nKadıköy/İstanbul\nAyşe Yılmaz\n0532 123 45 67"
        );

        Assert.Equal("+905321234567", parsed.Phone);
        Assert.Contains("0212 444 55 66", parsed.AddressLine);
    }

    /// <summary>
    /// Two different mobiles and nothing to say whose: neither is filled in — a wrong number is worse than none — and both
    /// are offered for the person to pick.
    /// </summary>
    [Fact]
    public void TwoDifferentNumbers_AreAskedAbout_NotGuessed()
    {
        var parsed = AddressParser.Parse(
            "Ayşe Yılmaz\n0532 123 45 67\nGül sk. no 3 annemin tel 0555 111 22 33\nKadıköy/İstanbul"
        );

        Assert.Null(parsed.Phone);
        Assert.Equal(["+905321234567", "+905551112233"], parsed.PhoneCandidates);
        Assert.Contains(AddressWarning.PhoneAmbiguous, parsed.Warnings);
        Assert.DoesNotContain(AddressWarning.PhoneMissing, parsed.Warnings);
        Assert.Equal("Ayşe Yılmaz", parsed.Name);
        // The number written into the address stays there with what it is; the one on its own line does not.
        Assert.Equal("Gül sk. no 3 annemin tel 0555 111 22 33", parsed.AddressLine);
    }

    /// <summary>A label settles it: the number after "Tel:" is the customer's.</summary>
    [Fact]
    public void OfTwoNumbers_TheLabelledOneIsTheCustomers()
    {
        var parsed = AddressParser.Parse(
            "Ad Soyad: Ayşe Yılmaz\nTel: 0532 123 45 67\nAdres: Gül sk. no 3, iş yeri 0555 111 22 33, Kadıköy/İstanbul"
        );

        Assert.Equal("+905321234567", parsed.Phone);
        Assert.Empty(parsed.PhoneCandidates);
    }

    [Fact]
    public void TheSameNumberTwice_IsOneNumber()
    {
        var parsed = AddressParser.Parse("Ayşe Yılmaz\n0532 123 45 67\nGül sk. no 3 (5321234567)\nKadıköy/İstanbul");

        Assert.Equal("+905321234567", parsed.Phone);
        Assert.Empty(parsed.PhoneCandidates);
    }

    /// <summary>
    /// The customer wrote two districts of the province: the province is sure, the district is asked about — and both stay
    /// in the address for the person to read.
    /// </summary>
    [Fact]
    public void TwoDistrictsOfTheProvince_AreAskedAbout_NotGuessed()
    {
        var parsed = AddressParser.Parse("Ayşe Yılmaz\n0532 123 45 67\nAdana Seyhan Gül sk. no 3 Çukurova Adana");

        Assert.Equal("Adana", parsed.City);
        Assert.Null(parsed.District);
        Assert.Equal(2, parsed.DistrictCandidates.Count);
        Assert.Contains("Seyhan", parsed.DistrictCandidates);
        Assert.Contains("Çukurova", parsed.DistrictCandidates);
        Assert.Contains(AddressWarning.DistrictAmbiguous, parsed.Warnings);
        Assert.DoesNotContain(AddressWarning.DistrictMissing, parsed.Warnings);
        Assert.Contains("Seyhan", parsed.AddressLine);
        Assert.Contains("Çukurova", parsed.AddressLine);
    }

    /// <summary>The same district written twice — in the address and again on the last line — is no contradiction.</summary>
    [Fact]
    public void TheSameDistrictTwice_IsOneDistrict()
    {
        var parsed = AddressParser.Parse("Ayşe Yılmaz\n0532 123 45 67\nGül sk. no 3 Kadıköy\nKadıköy / İstanbul");

        Assert.Equal("Kadıköy", parsed.District);
        Assert.Empty(parsed.DistrictCandidates);
    }

    [Fact]
    public void ANameWrittenTwice_IsTakenOnce() =>
        Assert.Equal("Berfin Ay", AddressParser.Parse("Berfin Ay berfin ay\n0532 123 45 67\nGül sk. no 3").Name);

    /// <summary>On one line, only two words before the first comma are taken for the name: a third may already be the
    /// neighbourhood ("Büşra Çan Işıklar, belen sk."), and an empty name is better than a wrong one.</summary>
    [Fact]
    public void OnOneLine_ThreeWordsBeforeTheComma_AreNotGuessed()
    {
        var parsed = AddressParser.Parse("Büşra Çan Işıklar, belen sokak no 3 Selçuklu Konya 0543 810 92 02");

        Assert.Null(parsed.Name);
        Assert.Equal("Selçuklu", parsed.District);
    }

    [Fact]
    public void AMistypedColon_IsNotASeparator() =>
        Assert.Equal(
            "Seyran apt. A blok kat;7 no;10",
            AddressParser.Parse("Seyran apt. A blok kat;7 no;10").AddressLine
        );

    /// <summary>A number that cannot be Turkish (no Turkish number starts with 6, 7 or 9) is no phone.</summary>
    [Theory]
    [InlineData("+90 987 846 92 66")]
    [InlineData("0 612 345 67 89")]
    public void ANumberNoTurkishPhoneStartsWith_IsNotAPhone(string typed) =>
        Assert.Null(AddressParser.NormalizePhone(typed));

    [Fact]
    public void AMessageWithNothingToTake_SaysWhatIsMissing()
    {
        var parsed = AddressParser.Parse("merhaba");

        Assert.Contains(AddressWarning.NameMissing, parsed.Warnings);
        Assert.Contains(AddressWarning.PhoneMissing, parsed.Warnings);
        Assert.Contains(AddressWarning.CityMissing, parsed.Warnings);
    }

    private static string Folded(string? value) => KuyumSmart.Domain.OrderTracking.OrderSearchText.Compact(value);
}
