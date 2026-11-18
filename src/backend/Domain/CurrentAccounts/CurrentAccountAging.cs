namespace KuyumSmart.Domain.CurrentAccounts;

/// <summary>One movement on a current account, reduced to what ageing needs: when, and how much.</summary>
/// <param name="Amount">
/// Signed the way the ledger signs it — positive increases what the customer owes.
/// </param>
public readonly record struct LedgerMovement(DateOnly OccurredOn, decimal Amount);

/// <summary>A customer's outstanding debt split by how long it has been outstanding.</summary>
/// <remarks>
/// Only debt is aged. When the tenant owes the customer there is nothing to chase, so every bucket is
/// zero and the credit balance is reported as a balance instead.
/// </remarks>
public readonly record struct AgingBuckets(decimal UpTo30, decimal Days31To60, decimal Days61To90, decimal Over90)
{
    /// <summary>
    /// The buckets summed. Equals the account's balance whenever the customer owes — the ageing row
    /// and the balance sit on the same screen, so they cannot be allowed to disagree.
    /// </summary>
    public decimal Total => UpTo30 + Days31To60 + Days61To90 + Over90;
}

/// <summary>
/// Ages a current account's debt (yaşlandırma) — "of the 45,000 they owe, how much has been sitting
/// there since spring".
/// </summary>
/// <remarks>
/// <para>A balance alone cannot answer that, and it is the question that decides who gets a phone
/// call: two customers owing 50,000 are not the same customer if one bought yesterday and the other
/// stopped paying in March.</para>
///
/// <para>Payments settle the oldest debt first, which is what both sides assume when nobody says
/// otherwise — money handed over the counter clears the oldest open slip. Under any other rule a
/// customer who pays a token amount every month would still show 90-day debt forever, and the one
/// number the tenant acts on would be the one number it could not trust.</para>
/// </remarks>
public static class CurrentAccountAging
{
    /// <summary>
    /// Splits what <paramref name="movements"/> leaves outstanding at <paramref name="asOf"/> into
    /// age buckets.
    /// </summary>
    /// <remarks>
    /// <paramref name="movements"/> may arrive in any order — it usually comes straight from a query,
    /// and FIFO that depends on arrival order is not FIFO. They must all be in the same settlement
    /// unit: grams and lira share no scale, and adding them would produce a number that means nothing.
    /// </remarks>
    public static AgingBuckets Age(IEnumerable<LedgerMovement> movements, DateOnly asOf)
    {
        // Open lots, oldest first. Always uniformly signed: a movement that meets its opposite settles
        // against it instead of being appended, so the list holds either debt or credit, never both.
        var open = new LinkedList<LedgerMovement>();

        foreach (var movement in movements.OrderBy(m => m.OccurredOn))
        {
            var amount = movement.Amount;

            while (amount != 0 && open.First is { } oldest && Math.Sign(oldest.Value.Amount) != Math.Sign(amount))
            {
                var settled = Math.Min(Math.Abs(amount), Math.Abs(oldest.Value.Amount));

                // Partial settlement leaves the remainder at its original date. That is the point of
                // ageing: paying 2,000 off a three-month-old 5,000 does not make the other 3,000 new.
                oldest.Value = oldest.Value with
                {
                    Amount = oldest.Value.Amount - Math.Sign(oldest.Value.Amount) * settled,
                };
                amount -= Math.Sign(amount) * settled;

                if (oldest.Value.Amount == 0)
                    open.RemoveFirst();
            }

            if (amount != 0)
                open.AddLast(movement with { Amount = amount });
        }

        var buckets = new decimal[4];

        foreach (var lot in open)
        {
            if (lot.Amount <= 0)
                continue;

            // A back-office entry dated tomorrow must not produce a negative age and land somewhere
            // absurd; it is simply not old yet.
            var days = Math.Max(0, asOf.DayNumber - lot.OccurredOn.DayNumber);

            buckets[BucketOf(days)] += lot.Amount;
        }

        return new AgingBuckets(buckets[0], buckets[1], buckets[2], buckets[3]);
    }

    /// <summary>
    /// Which bucket a debt of <paramref name="days"/> days falls in. Edges belong to the younger
    /// side — a 30-day term is not overdue on its last day.
    /// </summary>
    private static int BucketOf(int days) =>
        days switch
        {
            <= 30 => 0,
            <= 60 => 1,
            <= 90 => 2,
            _ => 3,
        };
}
