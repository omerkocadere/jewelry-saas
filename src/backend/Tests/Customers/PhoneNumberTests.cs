using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Tests.Customers;

/// <summary>
/// Pins how a phone number is stored, which is the same thing as pinning when two cards are the same
/// customer.
/// </summary>
/// <remarks>
/// <para>The phone number is how a counter finds a returning customer, and the unique index on it is
/// what stops the same person existing twice. That index compares stored text — so without a
/// canonical form <c>0532 111 22 33</c>, <c>05321112233</c> and <c>+90 532 111 22 33</c> are three
/// different customers with a third of the history each, and the shop finds out when someone denies
/// a debt that is on the other card.</para>
///
/// <para>Turkish mobile numbers are canonicalised to the eleven-digit <c>0XXXXXXXXXX</c> form the
/// counter dictates aloud. Anything that is not recognisably a Turkish number keeps its digits as
/// typed — guessing a country code for a foreign customer would merge two people who are not the
/// same.</para>
/// </remarks>
public class PhoneNumberTests
{
    private const string Canonical = "05321112233";

    [Theory]
    [InlineData("05321112233")]
    [InlineData("0532 111 22 33")]
    [InlineData("0532-111-22-33")]
    [InlineData("(0532) 111 22 33")]
    [InlineData(" 05321112233 ")]
    public void HowItWasTyped_DoesNotChangeWhoItIs(string typed)
    {
        Assert.Equal(Canonical, PhoneNumbers.Normalize(typed));
    }

    [Theory]
    [InlineData("+905321112233")]
    [InlineData("+90 532 111 22 33")]
    [InlineData("905321112233")]
    [InlineData("00905321112233")]
    public void TheCountryCode_IsTheSameNumber(string typed)
    {
        // A customer who gave their number to WhatsApp in international form and to the shop in local
        // form is one customer.
        Assert.Equal(Canonical, PhoneNumbers.Normalize(typed));
    }

    [Fact]
    public void TenDigitsWithoutTheLeadingZero_IsStillATurkishNumber()
    {
        Assert.Equal(Canonical, PhoneNumbers.Normalize("532 111 22 33"));
    }

    [Fact]
    public void AForeignNumber_KeepsItsDigits()
    {
        // No country code is guessed. Folding an unrecognised number into the Turkish shape would
        // merge two people who are not the same person.
        Assert.Equal("+4917612345678", PhoneNumbers.Normalize("+49 176 1234 5678"));
    }

    [Fact]
    public void ALandline_IsCanonicalisedLikeAMobile()
    {
        // Kurumsal cards carry these, and they collide the same way.
        Assert.Equal("03801234567", PhoneNumbers.Normalize("0380 123 45 67"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoNumber_StaysNoNumber(string? typed)
    {
        // The unique index is filtered on NOT NULL — an empty string would defeat it, so blank must
        // come back as null and not as "".
        Assert.Null(PhoneNumbers.Normalize(typed));
    }

    [Fact]
    public void TextThatIsNotANumberAtAll_ComesBackAsNull()
    {
        // Nothing to compare, and storing "yok" would let exactly one customer have it.
        Assert.Null(PhoneNumbers.Normalize("yok"));
    }

    [Fact]
    public void NormalisingTwice_ChangesNothing()
    {
        // The value is written on create and re-read on update; a non-idempotent rule would drift the
        // stored number every time the card was saved.
        var once = PhoneNumbers.Normalize("+90 532 111 22 33");

        Assert.Equal(once, PhoneNumbers.Normalize(once));
    }
}
