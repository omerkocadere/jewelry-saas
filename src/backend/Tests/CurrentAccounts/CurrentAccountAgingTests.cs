using KuyumSmart.Domain.CurrentAccounts;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// Pins the ageing of a customer's debt (yaşlandırma) — "of the 45,000 they owe, how much has been
/// sitting there for three months".
/// </summary>
/// <remarks>
/// <para>A single balance figure cannot answer that, and it is the question that decides who gets a
/// phone call. Two customers owing 50,000 are not the same customer if one of them bought yesterday
/// and the other stopped paying in spring.</para>
///
/// <para>Payments are applied oldest-debt-first (FIFO), which is what both sides assume when nobody
/// says otherwise: money handed over the counter settles the oldest open slip. Any other rule would
/// let a customer who pays regularly still show 90-day debt forever.</para>
/// </remarks>
public class CurrentAccountAgingTests
{
    private static readonly DateOnly Today = new(2026, 8, 22);

    private static LedgerMovement Sale(int daysAgo, decimal amount) => new(Today.AddDays(-daysAgo), amount);

    private static LedgerMovement Collection(int daysAgo, decimal amount) => new(Today.AddDays(-daysAgo), -amount);

    private static AgingBuckets Age(params LedgerMovement[] movements) =>
        CurrentAccountAging.Age(movements, Today);

    [Fact]
    public void AnEmptyLedger_AgesToNothing()
    {
        Assert.Equal(new AgingBuckets(0m, 0m, 0m, 0m), CurrentAccountAging.Age([], Today));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    public void DebtInsideAMonth_IsCurrent(int daysAgo)
    {
        // Day 30 is still inside the first bucket — the boundary belongs to the younger side, the way
        // a "30 günlük vade" is not overdue on its last day.
        Assert.Equal(1_000m, Age(Sale(daysAgo, 1_000m)).UpTo30);
    }

    [Fact]
    public void DebtLandsInTheBucketItsAgeSays()
    {
        var aged = Age(Sale(10, 1_000m), Sale(45, 2_000m), Sale(75, 3_000m), Sale(200, 4_000m));

        Assert.Equal(new AgingBuckets(1_000m, 2_000m, 3_000m, 4_000m), aged);
    }

    [Theory]
    [InlineData(31, 60)]
    [InlineData(61, 90)]
    public void BucketEdges_AreInclusiveOnBothEnds(int firstDay, int lastDay)
    {
        var aged = Age(Sale(firstDay, 100m), Sale(lastDay, 100m));

        // Both days belong to the same bucket, so the whole 200 sits in exactly one of them.
        Assert.Equal(200m, aged.Total);
        Assert.Single(new[] { aged.UpTo30, aged.Days31To60, aged.Days61To90, aged.Over90 }, b => b == 200m);
    }

    // ── FIFO settlement ───────────────────────────────────────────────────────

    [Fact]
    public void APayment_ClearsTheOldestDebtFirst()
    {
        // 5,000 old + 3,000 new, then 5,000 paid. The old slip is settled; what is left is the new one.
        var aged = Age(Sale(120, 5_000m), Sale(5, 3_000m), Collection(1, 5_000m));

        Assert.Equal(0m, aged.Over90);
        Assert.Equal(3_000m, aged.UpTo30);
    }

    [Fact]
    public void APartialPayment_LeavesTheRemainderAtItsOriginalAge()
    {
        // Paying 2,000 off a 5,000 slip does not make the other 3,000 younger. This is the whole point
        // of ageing: a customer who pays a token amount every month must not reset to "current".
        var aged = Age(Sale(120, 5_000m), Collection(1, 2_000m));

        Assert.Equal(3_000m, aged.Over90);
        Assert.Equal(0m, aged.UpTo30);
    }

    [Fact]
    public void APaymentBiggerThanTheDebt_LeavesNothingToAge()
    {
        // The shop now owes the customer. There is no debt to chase, so every bucket is empty — the
        // credit balance is shown as a balance, not as ageing.
        var aged = Age(Sale(120, 5_000m), Collection(1, 8_000m));

        Assert.Equal(new AgingBuckets(0m, 0m, 0m, 0m), aged);
    }

    [Fact]
    public void APrepayment_IsConsumedByTheDebtThatFollowsIt()
    {
        // Money left on account before there was anything to owe. Ordinary in this trade — a customer
        // pays in advance on an order. It must offset the later sale, not sit beside it.
        var aged = Age(Collection(60, 4_000m), Sale(10, 10_000m));

        Assert.Equal(6_000m, aged.UpTo30);
        Assert.Equal(6_000m, aged.Total);
    }

    [Fact]
    public void MovementsOutOfOrder_AgeTheSameAsMovementsInOrder()
    {
        // The list comes from the database; nothing guarantees it arrives sorted. FIFO that depends on
        // arrival order is not FIFO.
        LedgerMovement[] ordered = [Sale(120, 5_000m), Sale(5, 3_000m), Collection(1, 5_000m)];

        Assert.Equal(CurrentAccountAging.Age(ordered, Today), CurrentAccountAging.Age(ordered.Reverse(), Today));
    }

    // ── The invariant the list header depends on ──────────────────────────────

    [Fact]
    public void Total_EqualsTheBalance_WhenTheCustomerOwes()
    {
        // The ageing row sits under the balance on the same screen. If they disagree, both are wrong.
        LedgerMovement[] movements = [Sale(120, 5_000m), Sale(45, 2_000m), Collection(10, 1_500m), Sale(2, 900m)];

        Assert.Equal(movements.Sum(m => m.Amount), CurrentAccountAging.Age(movements, Today).Total);
    }

    [Fact]
    public void FutureDatedMovements_AreTreatedAsToday()
    {
        // A back-office entry dated tomorrow must not produce a negative age and land somewhere absurd.
        Assert.Equal(1_000m, CurrentAccountAging.Age([new LedgerMovement(Today.AddDays(3), 1_000m)], Today).UpTo30);
    }
}
