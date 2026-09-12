using System.Globalization;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// The figure a refused line quotes back, as the seller actually reads it.
/// </summary>
/// <remarks>
/// <para>The message is the whole point of these two errors — a refusal that names no number leaves
/// the seller retyping with a customer waiting — so the formatting is worth pinning rather than
/// assuming. <c>{0:N2}</c> goes through <c>string.Format</c> on the request's culture, which is what
/// puts the thousands separator and the decimal comma in the right places for a Turkish counter and
/// swaps them for a German one.</para>
///
/// <para>A wrong separator here is not cosmetic: <c>11.220</c> read as eleven thousand or as eleven
/// point two two is a factor of a thousand, on the one line telling a seller what they may take.</para>
/// </remarks>
public class SalePriceErrorTests
{
    private const string TurkishFloor = "Bu satırda en az {0:N2} {1} alabilirsin.";
    private const string GermanCeiling = "Für diese Position dürfen Sie höchstens {0:N2} {1} zahlen.";

    [Fact]
    public void TheFloorReadsAsMoneyInTurkish()
    {
        var error = SaleErrors.PriceBelowSellerFloor(11_220.30m, "TRY");

        var message = WithCulture("tr-TR", () => error.ApplyArgs(TurkishFloor));

        Assert.Equal("Bu satırda en az 11.220,30 TRY alabilirsin.", message);
    }

    [Fact]
    public void TheCeilingReadsAsMoneyInGerman()
    {
        var error = SaleErrors.PriceAboveSellerCeiling(15_561m, "EUR");

        var message = WithCulture("de-DE", () => error.ApplyArgs(GermanCeiling));

        Assert.Equal("Für diese Position dürfen Sie höchstens 15.561,00 EUR zahlen.", message);
    }

    [Fact]
    public void TheSameFigureSwapsItsSeparatorsForAnEnglishReader()
    {
        // The one that catches a hard-coded format: tr and en disagree about both marks, so a figure
        // formatted on the wrong culture reads as a different number rather than as a typo.
        var error = SaleErrors.PriceBelowSellerFloor(11_220.30m, "TRY");

        var message = WithCulture("en-US", () => error.ApplyArgs("At least {0:N2} {1}."));

        Assert.Equal("At least 11,220.30 TRY.", message);
    }

    [Fact]
    public void TheSilentRefusalStillCarriesNoFigure()
    {
        // The pair's other half. Nothing to substitute, and nothing that could substitute a cost.
        Assert.Null(SaleErrors.PriceOutsideSellerLatitude.MessageArgs);
    }

    private static T WithCulture<T>(string culture, Func<T> read)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);

        try
        {
            return read();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
