using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// Pins the risk limit (risk limiti) a tenant sets on a customer's current account.
/// </summary>
/// <remarks>
/// <para>Veresiye is normal in this trade, and so is a jeweler deciding a particular customer may
/// carry at most so much. The limit exists to be checked at the counter, before the goods leave —
/// which means it has to answer about the balance the sale <i>would</i> produce, not the one that
/// already exists.</para>
///
/// <para>A limit is set in one unit. A tenant that caps lira exposure has said nothing about gold, and
/// this must not quietly cap it too.</para>
/// </remarks>
public class CreditLimitTests
{
    private static CurrentAccount WithLimit(decimal? limit, SettlementUnit? unit = SettlementUnit.TRY)
    {
        var account = CurrentAccount.Open(counterpartyId: 7);
        account.SetCreditLimit(limit, limit is null ? null : unit);

        return account;
    }

    [Fact]
    public void NoLimit_MeansNoCeiling()
    {
        // The default. Most customers never get one.
        Assert.False(WithLimit(null).ExceedsCreditLimit(SettlementUnit.TRY, 999_999m));
    }

    [Fact]
    public void ABalanceUnderTheLimit_IsFine()
    {
        Assert.False(WithLimit(50_000m).ExceedsCreditLimit(SettlementUnit.TRY, 49_999m));
    }

    [Fact]
    public void ABalanceExactlyAtTheLimit_IsFine()
    {
        // The limit is a ceiling the customer may reach, not one they must stay under.
        Assert.False(WithLimit(50_000m).ExceedsCreditLimit(SettlementUnit.TRY, 50_000m));
    }

    [Fact]
    public void ABalanceOverTheLimit_IsNot()
    {
        Assert.True(WithLimit(50_000m).ExceedsCreditLimit(SettlementUnit.TRY, 50_000.01m));
    }

    [Fact]
    public void ALimitInLira_SaysNothingAboutGold()
    {
        // A tenant that capped lira exposure has not capped gold. Applying the number across units
        // would read "50,000" as grams and refuse every gold sale.
        Assert.False(WithLimit(50_000m).ExceedsCreditLimit(SettlementUnit.PureGoldGram, 999m));
    }

    [Fact]
    public void ACreditBalance_NeverExceedsALimit()
    {
        // Negative means the tenant owes the customer. There is no risk in that direction.
        Assert.False(WithLimit(50_000m).ExceedsCreditLimit(SettlementUnit.TRY, -80_000m));
    }

    [Fact]
    public void ALimitCanBeSetInGrams()
    {
        // "En fazla 100 gram borçlanabilir" is as ordinary a sentence as the lira one.
        var account = WithLimit(100m, SettlementUnit.PureGoldGram);

        Assert.True(account.ExceedsCreditLimit(SettlementUnit.PureGoldGram, 101m));
        Assert.False(account.ExceedsCreditLimit(SettlementUnit.TRY, 1_000_000m));
    }

    [Fact]
    public void ClearingTheLimit_RemovesItsUnitToo()
    {
        var account = WithLimit(50_000m);
        account.SetCreditLimit(null, null);

        Assert.Null(account.CreditLimit);
        Assert.Null(account.CreditLimitUnit);
        Assert.False(account.ExceedsCreditLimit(SettlementUnit.TRY, 999_999m));
    }

    [Fact]
    public void ALimitWithoutAUnit_IsRejected()
    {
        // "50,000 of what?" — a limit whose unit is unknown cannot be checked against anything.
        var account = CurrentAccount.Open(counterpartyId: 7);

        Assert.Throws<ArgumentNullException>(() => account.SetCreditLimit(50_000m, null));
    }

    [Fact]
    public void ANegativeLimit_IsRejected()
    {
        var account = CurrentAccount.Open(counterpartyId: 7);

        Assert.Throws<ArgumentOutOfRangeException>(() => account.SetCreditLimit(-1m, SettlementUnit.TRY));
    }

    [Fact]
    public void ANewAccount_IsActiveAndUnlimited()
    {
        var account = CurrentAccount.Open(counterpartyId: 7);

        Assert.True(account.IsActive);
        Assert.Null(account.CreditLimit);
    }
}
