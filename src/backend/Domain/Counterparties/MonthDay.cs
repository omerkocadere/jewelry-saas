namespace KuyumSmart.Domain.Counterparties;

/// <summary>A day of the year without a year — how a birthday or an anniversary actually repeats.</summary>
/// <remarks>
/// Stored on <see cref="CounterpartySpecialDate"/> as two persisted computed columns so the reminder
/// query can match an indexed month and day instead of doing date arithmetic per row.
/// </remarks>
public readonly record struct MonthDay(int Month, int Day)
{
    /// <summary>The recurring day a dated event falls on — its year dropped.</summary>
    /// <remarks>
    /// Named because <c>new MonthDay(d.Month, d.Day)</c> was spelled out at five call sites, and the
    /// two arguments are the same type: transposed, it compiles and quietly moves every reminder to
    /// the wrong day.
    /// </remarks>
    public static MonthDay Of(DateOnly date) => new(date.Month, date.Day);
}
