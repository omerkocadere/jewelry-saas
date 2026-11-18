using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Counterparties;

/// <summary>
/// Pins how a phone number is stored, which is the same thing as pinning when two cards are the same
/// customer.
/// </summary>
/// <remarks>
/// <para>The phone number is how a counter finds a returning customer, and the unique index on it is
/// what stops the same person existing twice. That index compares stored text — so without a
/// canonical form <c>0532 111 22 33</c>, <c>05321112233</c> and <c>+90 532 111 22 33</c> are three
/// different customers with a third of the history each, and the tenant finds out when someone denies
/// a debt that is on the other card.</para>
///
/// <para>That form is E.164, and it is canonical for every country rather than for Turkey alone —
/// which is what makes a London customer an ordinary row instead of a number kept "as typed" with
/// nothing to compare it against.</para>
/// </remarks>
public class PhoneNumberTests
{
    private const string Canonical = "+905321112233";

    private static string? Normalize(string? typed)
    {
        Assert.True(CounterpartyPhoneNumber.TryNormalize(typed, out var e164));
        return e164;
    }

    [Theory]
    [InlineData("05321112233")]
    [InlineData("0532 111 22 33")]
    [InlineData("0532-111-22-33")]
    [InlineData("(0532) 111 22 33")]
    [InlineData(" 05321112233 ")]
    [InlineData("532 111 22 33")]
    public void HowItWasTyped_DoesNotChangeWhoItIs(string typed)
    {
        Assert.Equal(Canonical, Normalize(typed));
    }

    [Theory]
    [InlineData("+905321112233")]
    [InlineData("+90 532 111 22 33")]
    [InlineData("00905321112233")]
    public void TheCountryCode_IsTheSameNumber(string typed)
    {
        // A customer who gave their number to WhatsApp in international form and to the tenant in local
        // form is one customer.
        Assert.Equal(Canonical, Normalize(typed));
    }

    [Theory]
    [InlineData("+44 7911 123456", "+447911123456")]
    [InlineData("+49 176 12345678", "+4917612345678")]
    public void AForeignNumber_IsCanonicalisedLikeAnyOther(string typed, string expected)
    {
        // The point of E.164: a foreign number gets the same protection from duplicates as a local
        // one, rather than being stored however it happened to be typed.
        Assert.Equal(expected, Normalize(typed));
    }

    [Fact]
    public void ALandline_IsCanonicalisedLikeAMobile()
    {
        // Kurumsal cards carry these, and they collide the same way.
        Assert.Equal("+903801234567", Normalize("0380 123 45 67"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoNumber_StaysNoNumber(string? typed)
    {
        // The unique index is filtered on NOT NULL — an empty string would defeat it, so blank must
        // come back as null and not as "".
        Assert.Null(Normalize(typed));
    }

    [Theory]
    [InlineData("yok")]
    [InlineData("123")]
    [InlineData("0532 111 22")]
    [InlineData("07911 123456")]
    public void SomethingThatIsNoNumberAnywhere_IsRejected(string typed)
    {
        // Rejected, not stored as typed. The last one is the trap worth pinning: a London number
        // without its +44 is read against Turkey, where no such number exists — so the counter is
        // told to add the country code instead of the tenant keeping a number it cannot dial.
        Assert.False(CounterpartyPhoneNumber.TryNormalize(typed, out var e164));
        Assert.Null(e164);
    }

    [Fact]
    public void NormalisingTwice_ChangesNothing()
    {
        // The value is written on create and re-read on update; a non-idempotent rule would drift the
        // stored number every time the card was saved.
        var once = Normalize("+90 532 111 22 33");

        Assert.Equal(once, Normalize(once));
    }

    [Theory]
    [InlineData("0532 111", "532111")]
    [InlineData("532111", "532111")]
    [InlineData("+90 532 111", "90532111")]
    public void SearchDropsTheTrunkZero_SoATypedNumberReachesAStoredOne(string typed, string expected)
    {
        // The stored form has no trunk zero. Left in, a counter typing the number the way they
        // dictate it would match nothing at all.
        Assert.Equal(expected, CounterpartyPhoneNumber.ToSearchDigits(typed));
    }
}
