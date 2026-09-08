using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Valuables;

/// <summary>
/// Pins <see cref="SettlementUnit"/> — the unit a current-account balance is denominated in.
/// </summary>
/// <remarks>
/// A jeweler's ledger runs in two registers at once: money and fine gold. "15.000 TL and 12.4 g of
/// has" is one customer's position, not two. Folding both into one enum is what lets a balance row,
/// a ledger entry and a statement column share a single shape.
/// </remarks>
public class SettlementUnitTests
{
    [Theory]
    [InlineData(SettlementUnit.TRY)]
    [InlineData(SettlementUnit.USD)]
    [InlineData(SettlementUnit.EUR)]
    [InlineData(SettlementUnit.GBP)]
    public void Currencies_AreCurrenciesAndNotMetals(SettlementUnit unit)
    {
        Assert.True(unit.IsCurrency());
        Assert.False(unit.IsMetal());
    }

    [Theory]
    [InlineData(SettlementUnit.PureGoldGram)]
    [InlineData(SettlementUnit.PureSilverGram)]
    public void Metals_AreMetalsAndNotCurrencies(SettlementUnit unit)
    {
        Assert.True(unit.IsMetal());
        Assert.False(unit.IsCurrency());
    }

    [Fact]
    public void EveryMember_IsExactlyOneOfCurrencyOrMetal()
    {
        // A member in neither bucket silently drops out of both the money and the metal column on a
        // statement, which reads as a zero balance rather than as an unhandled unit.
        foreach (var unit in Enum.GetValues<SettlementUnit>())
            Assert.True(unit.IsCurrency() ^ unit.IsMetal(), $"{unit} is neither or both.");
    }

    [Theory]
    [InlineData(SettlementUnit.TRY, DisplayCurrency.TRY)]
    [InlineData(SettlementUnit.USD, DisplayCurrency.USD)]
    [InlineData(SettlementUnit.EUR, DisplayCurrency.EUR)]
    public void PricingCurrencies_MapOntoDisplayCurrency(SettlementUnit unit, DisplayCurrency expected)
    {
        Assert.Equal(expected, unit.ToDisplayCurrency());
    }

    [Theory]
    [InlineData(SettlementUnit.GBP)]
    [InlineData(SettlementUnit.PureGoldGram)]
    [InlineData(SettlementUnit.PureSilverGram)]
    public void UnitsWithNoLiveRate_MapToNoDisplayCurrency(SettlementUnit unit)
    {
        // Sterling is a unit a balance may be carried in but the pricing engine has no rate pair for,
        // so its line price is typed in and it cannot enter a drawer at all — see
        // SterlingCannotEnterADrawerTests. Returning null is what forces both, rather than silently
        // pricing sterling as if it were lira.
        Assert.Null(unit.ToDisplayCurrency());
    }

    [Theory]
    [InlineData(DisplayCurrency.TRY, SettlementUnit.TRY)]
    [InlineData(DisplayCurrency.USD, SettlementUnit.USD)]
    [InlineData(DisplayCurrency.EUR, SettlementUnit.EUR)]
    public void DisplayCurrency_MapsBack(DisplayCurrency currency, SettlementUnit expected)
    {
        Assert.Equal(expected, currency.ToSettlementUnit());
    }

    [Fact]
    public void PricingCurrencies_ShareTheirNumericValueWithDisplayCurrency()
    {
        // Deliberate: the two enums are stored as ints in different tables and read side by side in
        // reports. Divergent numbering would make a raw-SQL join look right and be wrong.
        foreach (var currency in Enum.GetValues<DisplayCurrency>())
            Assert.Equal((int)currency, (int)currency.ToSettlementUnit());
    }
}
