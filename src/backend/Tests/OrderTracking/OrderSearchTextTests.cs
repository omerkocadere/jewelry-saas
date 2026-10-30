using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The tenant finds an order by the letters on a piece, however the customer wrote them: "N K C", "NKC", "N,K,C". And by a
/// name typed with or without its Turkish marks.
/// </summary>
public class OrderSearchTextTests
{
    [Theory]
    [InlineData("N K C")]
    [InlineData("NKC")]
    [InlineData("n,k,c")]
    [InlineData("N+K+C")]
    [InlineData("N.K.C")]
    [InlineData("  n - k - c ")]
    public void LettersHoweverSpaced_AreOneSearch(string typed) => Assert.Equal("nkc", OrderSearchText.Compact(typed));

    [Theory]
    [InlineData("İrem", "irem")]
    [InlineData("IŞIK", "isik")]
    [InlineData("ışık", "isik")]
    [InlineData("Başak Yılmaz", "basakyilmaz")]
    [InlineData("Ömer Çağlar", "omercaglar")]
    public void TurkishMarks_FoldAway(string typed, string folded) =>
        Assert.Equal(folded, OrderSearchText.Compact(typed));

    [Fact]
    public void PartOfAWord_IsFound_TheWayTheTenantSearches()
    {
        var key = OrderSearchText.KeyOf(["1042", "Ozan Unutkan", "N K C 6 numara kalp"]);

        Assert.Contains(OrderSearchText.Compact("unut"), key);
        Assert.Contains(OrderSearchText.Compact("NKC"), key);
        Assert.Contains(OrderSearchText.Compact("6 numara"), key);
    }

    /// <summary>The fields are kept apart: the end of the name and the start of the letters never make a match together.</summary>
    [Fact]
    public void ASearch_NeverSpansTwoFields()
    {
        var key = OrderSearchText.KeyOf(["Ayşe Ak", "NKC"]);

        Assert.DoesNotContain(OrderSearchText.Compact("akn"), key);
    }

    [Fact]
    public void EmptyFields_AreLeftOut() =>
        Assert.Equal("ayse|nkc", OrderSearchText.KeyOf(["Ayşe", null, "  ", "NKC"]));
}
