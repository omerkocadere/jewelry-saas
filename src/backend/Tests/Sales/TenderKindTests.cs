using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins what each way of paying actually does to the shop.
/// </summary>
/// <remarks>
/// Three separate questions hang off this enum, and getting any of them wrong is silent: what the
/// tender is made of (which drawer row it lands on), whether anything physical reached the drawer
/// (which decides the morning count), and whether the line needs a bank account or an instalment
/// count.
/// </remarks>
public class TenderKindTests
{
    [Theory]
    [InlineData(TenderKind.ScrapGold, ValuableKind.ScrapGold)]
    [InlineData(TenderKind.GoldCoin, ValuableKind.GoldCoin)]
    [InlineData(TenderKind.GoldBar, ValuableKind.GoldBar)]
    [InlineData(TenderKind.ScrapSilver, ValuableKind.ScrapSilver)]
    [InlineData(TenderKind.SilverBar, ValuableKind.SilverBar)]
    [InlineData(TenderKind.Cash, ValuableKind.Cash)]
    [InlineData(TenderKind.CreditCard, ValuableKind.Cash)]
    [InlineData(TenderKind.BankTransfer, ValuableKind.Cash)]
    public void EachTender_NamesTheValuableItIsMadeOf(TenderKind kind, ValuableKind expected)
    {
        // The instrument and the substance are different axes: a card and a banknote are both money,
        // and only one of them can be counted at close of day. Pinning the mapping keeps a tender's
        // ValuableRef from disagreeing with the button the seller pressed.
        Assert.Equal(expected, kind.ToValuableKind());
    }

    [Fact]
    public void EveryTender_NamesASubstance()
    {
        // The mapping is a total record on the frontend and a switch here. A kind added to the enum
        // without a substance would fall through to cash, and a silver ingot would be booked as
        // banknotes — nothing would fail, the money would simply land in the wrong drawer row.
        foreach (var kind in Enum.GetValues<TenderKind>())
            Assert.True(Enum.IsDefined(kind.ToValuableKind()), $"{kind} maps to no valuable.");
    }

    [Theory]
    [InlineData(TenderKind.Cash)]
    [InlineData(TenderKind.ScrapGold)]
    [InlineData(TenderKind.GoldCoin)]
    [InlineData(TenderKind.GoldBar)]
    [InlineData(TenderKind.ScrapSilver)]
    [InlineData(TenderKind.SilverBar)]
    public void WhatArrivesPhysically_MovesTheDrawer(TenderKind kind)
    {
        Assert.True(kind.MovesTheDrawer());
    }

    [Theory]
    [InlineData(TenderKind.CreditCard)]
    [InlineData(TenderKind.BankTransfer)]
    public void BankedTenders_DoNotMoveTheDrawer(TenderKind kind)
    {
        // The money is real but it is at the bank, not in the çekmece. Booking it as drawer cash
        // would inflate the expected count by exactly the card total, and every morning count would
        // come up short with nothing to point at.
        Assert.False(kind.MovesTheDrawer());
    }

    [Fact]
    public void EveryMetalTender_AlsoMovesTheDrawer()
    {
        // Metal that pays for a purchase is metal now sitting in the drawer. Metal that did not move
        // the drawer would be stock the shop owns and cannot count.
        foreach (var kind in Enum.GetValues<TenderKind>().Where(k => k.ToValuableKind() != ValuableKind.Cash))
            Assert.True(kind.MovesTheDrawer(), $"{kind} is metal that never reaches a drawer.");
    }

    [Fact]
    public void OnlyACard_TakesInstalments()
    {
        foreach (var kind in Enum.GetValues<TenderKind>())
            Assert.Equal(kind == TenderKind.CreditCard, kind.AllowsInstalments());
    }

    [Fact]
    public void OnlyATransfer_NamesABankAccount()
    {
        foreach (var kind in Enum.GetValues<TenderKind>())
            Assert.Equal(kind == TenderKind.BankTransfer, kind.RequiresBankAccount());
    }

    [Fact]
    public void ThereIsNoCurrentAccountTender()
    {
        // Deliberate. What the customer still owes is the residual — items minus tenders — and it is
        // computed, never typed. A tender line for it would let one document say two different things
        // about the same debt and balance anyway.
        Assert.DoesNotContain(Enum.GetNames<TenderKind>(), n => n.Contains("Current", StringComparison.Ordinal));
    }
}
