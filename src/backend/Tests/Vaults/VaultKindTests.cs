using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// What separates a drawer from a bank account, and what does not.
/// </summary>
/// <remarks>
/// <para>The two are one entity because the cost model never asked which vault a valuable was in —
/// quantity lives in a place, cost belongs to the shop. So the seal, the never-negative balance, the
/// movement history, transfers and counts all apply to a bank account unchanged, and the only things
/// worth pinning are the three that differ: where it stands, what it is denominated in, and what it
/// will take.</para>
///
/// <para>Pinned on the entity rather than on a handler because there were three writers and the
/// fourth would have been the one that forgot.</para>
/// </remarks>
public class VaultKindTests
{
    [Fact]
    public void ADrawerStandsInAStore()
    {
        var drawer = Vault.OpenDrawer("Kasa 2", storeId: 7);

        Assert.Equal(VaultKind.Drawer, drawer.Kind);
        Assert.Equal(7, drawer.StoreId);
        Assert.Null(drawer.Currency);
    }

    /// <summary>
    /// And stands in a real one: a drawer filed under store zero would pass every store filter written
    /// as an equality and belong to nobody.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ADrawerNeedsARealStore(int storeId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Vault.OpenDrawer("Kasa", storeId));
    }

    /// <summary>
    /// A bank account is in no branch, and the null is load-bearing: it is what keeps an account out of
    /// the rule that two drawers may not transfer across stores, because a havale is not a journey
    /// anybody makes.
    /// </summary>
    [Fact]
    public void ABankAccountStandsInNoStore()
    {
        var account = Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY, "TR000000000000000000000000");

        Assert.Equal(VaultKind.Bank, account.Kind);
        Assert.Null(account.StoreId);
        Assert.Equal(SettlementUnit.TRY, account.Currency);
    }

    [Fact]
    public void ABankAccountCannotBeFiledUnderABranch()
    {
        var account = Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY);

        Assert.Throws<InvalidOperationException>(() => account.MoveTo(1));
    }

    [Fact]
    public void ADrawerHasNoAccountNumberToCorrect()
    {
        var drawer = Vault.OpenDrawer("Kasa 2", storeId: 7);

        Assert.Throws<InvalidOperationException>(() => drawer.UpdateIban("TR00"));
    }

    /// <summary>A counter trades in everything, so its drawer takes everything.</summary>
    [Fact]
    public void ADrawerHoldsAnythingACounterTrades()
    {
        var drawer = Vault.OpenDrawer("Kasa 2", storeId: 7);

        Assert.True(drawer.Holds(ValuableRef.Cash(SettlementUnit.TRY)));
        Assert.True(drawer.Holds(ValuableRef.Cash(SettlementUnit.USD)));
        Assert.True(drawer.Holds(ValuableRef.ScrapGold(Karat.Karat22)));
        Assert.True(drawer.Holds(ValuableRef.Coin(1)));
    }

    /// <summary>
    /// No branch will take three çeyrek, and lira credited to a dollar account is a balance the
    /// statement will never agree with.
    /// </summary>
    [Fact]
    public void ABankAccountHoldsOnlyItsOwnMoney()
    {
        var account = Vault.OpenBankAccount("Garanti TL", SettlementUnit.TRY);

        Assert.True(account.Holds(ValuableRef.Cash(SettlementUnit.TRY)));
        Assert.False(account.Holds(ValuableRef.Cash(SettlementUnit.USD)));
        Assert.False(account.Holds(ValuableRef.ScrapGold(Karat.Karat22)));
        Assert.False(account.Holds(ValuableRef.Coin(1)));
    }

    /// <summary>A dollar account takes dollars — the rule is its own currency, not lira.</summary>
    [Fact]
    public void AForeignAccountHoldsItsOwnMoneyRatherThanLira()
    {
        var account = Vault.OpenBankAccount("Garanti USD", SettlementUnit.USD);

        Assert.True(account.Holds(ValuableRef.Cash(SettlementUnit.USD)));
        Assert.False(account.Holds(ValuableRef.Cash(SettlementUnit.TRY)));
    }

    /// <summary>
    /// Sterling may be carried on a customer's cari and can enter no holding: nothing prices it in fine
    /// gold, so every arrival would be refused as uncosted — and one that slipped through would make
    /// <c>CarryingUnitCost</c> answer nothing for lira-at-the-bank for good.
    /// </summary>
    [Fact]
    public void AnAccountInAMoneyNothingCanPrice_IsRefusedAtTheDoor()
    {
        Assert.Throws<ArgumentException>(() => Vault.OpenBankAccount("Barclays", SettlementUnit.GBP));
    }

    [Theory]
    [InlineData(SettlementUnit.PureGoldGram)]
    [InlineData(SettlementUnit.PureSilverGram)]
    public void AnAccountDenominatedInMetal_IsNotABankAccount(SettlementUnit unit)
    {
        Assert.Throws<ArgumentException>(() => Vault.OpenBankAccount("Külçe hesabı", unit));
    }

    /// <summary>Every money the shop prices in can be an account, so the rule refuses nothing real.</summary>
    [Theory]
    [InlineData(SettlementUnit.TRY)]
    [InlineData(SettlementUnit.USD)]
    [InlineData(SettlementUnit.EUR)]
    public void EveryPriceableMoney_CanBeAnAccount(SettlementUnit unit)
    {
        Assert.Equal(unit, Vault.OpenBankAccount("Hesap", unit).Currency);
    }
}
