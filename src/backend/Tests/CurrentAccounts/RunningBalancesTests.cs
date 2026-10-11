using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// The "Bakiye" column of the ledger tab: the balance after each movement of a page, worked backwards from
/// the one figure the database sums.
/// </summary>
public class RunningBalancesTests
{
    [Fact]
    public void EachOlderMovement_StandsWhereTheNewerOneLeftItBeforeItsOwnAmount()
    {
        // Newest first: +100, then -30, then +50. The account ends at 120, so before the +100 it was 20,
        // before the -30 it was 50, before the +50 it was 0.
        var after = RunningBalances.After(
            [(SettlementUnit.TRY, 100m), (SettlementUnit.TRY, -30m), (SettlementUnit.TRY, 50m)],
            new Dictionary<SettlementUnit, decimal> { [SettlementUnit.TRY] = 120m }
        );

        Assert.Equal([120m, 20m, 50m], after);
    }

    [Fact]
    public void EveryUnitIsItsOwnRegister()
    {
        // A gram movement between two lira ones must not move the lira balance.
        var after = RunningBalances.After(
            [(SettlementUnit.TRY, 10m), (SettlementUnit.PureGoldGram, 5m), (SettlementUnit.TRY, 7m)],
            new Dictionary<SettlementUnit, decimal>
            {
                [SettlementUnit.TRY] = 100m,
                [SettlementUnit.PureGoldGram] = 5m,
            }
        );

        Assert.Equal([100m, 5m, 90m], after);
    }

    [Fact]
    public void AnEmptyPage_HasNoBalances()
    {
        Assert.Empty(RunningBalances.After([], new Dictionary<SettlementUnit, decimal>()));
    }
}
