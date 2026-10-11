namespace KuyumSmart.Application.Reports.Common;

/// <summary>
/// Windows the two report responses have to agree on, defined once because agreeing is the whole
/// requirement.
/// </summary>
/// <remarks>
/// Here rather than on either handler for the reason the DTOs beside it are: a span that only
/// matters because a second response uses the same one is not owned by either of them. This started
/// as two <c>400</c>s in two files with a comment on each saying they must match — which nothing
/// enforces, and whose failure is silent: the chart just compares series of different lengths.
/// </remarks>
public static class ReportWindows
{
    /// <summary>
    /// How far back the daily sales series and the daily intake series both reach on the wire.
    /// </summary>
    /// <remarks>
    /// <para>Wide enough for everything the dashboard derives from a daily series — a 364-day
    /// calendar, 26 weeks of trend, and a month-over-month comparison that needs the month before
    /// last — with a few weeks of slack rather than exactly enough.</para>
    ///
    /// <para><b>The two spans must be equal, not merely similar.</b> The stock-flow chart draws
    /// sold against added week by week; series covering different spans would compare nothing.</para>
    ///
    /// <para>Not on the wire: the client sizes each view itself and only needs the server to have
    /// sent enough. The hourly window is different — that one is printed in a label, so it travels.</para>
    /// </remarks>
    public const int DailyDays = 400;

    /// <summary>
    /// The Unix epoch as a calendar date — the day both daily series count their days from.
    /// </summary>
    /// <remarks>
    /// <b>A day is bucketed as a count of days from the epoch, never as <c>.Year</c> / <c>.Month</c> /
    /// <c>.Day</c>.</b> On a <c>DateTimeOffset</c> those translate to <c>DATEPART</c>, which reads the
    /// clock the row was stamped with, while <c>DATEDIFF</c> from the epoch counts in UTC — and UTC is
    /// what every window either series is cut on and summed over is. The whole account is on
    /// <c>MeasuredSale.MonthIndex</c>.
    /// </remarks>
    public static readonly DateOnly EpochDay = DateOnly.FromDateTime(DateTime.UnixEpoch);
}
