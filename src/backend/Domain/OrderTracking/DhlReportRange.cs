namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// The days a DHL report covers, both ends included — what its title says ("1.10.2026 ile 2.11.2026 Arası Gönderi Takip
/// Raporu"), else the first and last ship day of its rows. The earlier day is always <see cref="From"/>.
/// </summary>
public sealed record DhlReportRange
{
    public DateOnly From { get; }

    public DateOnly To { get; }

    private DhlReportRange(DateOnly from, DateOnly to)
    {
        From = from;
        To = to;
    }

    /// <summary>The days from the earlier of the two to the later, whichever way round they are given.</summary>
    public static DhlReportRange Between(DateOnly one, DateOnly other) =>
        one <= other ? new(one, other) : new(other, one);
}
