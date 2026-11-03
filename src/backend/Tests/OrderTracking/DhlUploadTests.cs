using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>An upload of DHL's export as its journal keeps it: the counts, and the days the report covered.</summary>
public class DhlUploadTests
{
    private static readonly DateOnly Cutoff = new(2026, 10, 15);

    [Fact]
    public void AnUpload_KeepsTheDaysItsReportCovered()
    {
        var upload = DhlUpload.Record(
            "GonderiTakip.xls",
            1,
            2,
            3,
            4,
            [],
            Cutoff,
            DhlReportRange.Between(new DateOnly(2026, 11, 2), new DateOnly(2026, 10, 1))
        );

        Assert.Equal(
            (new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 2)),
            (upload.RangeFrom!.Value, upload.RangeTo!.Value)
        );
        Assert.Equal(10, upload.Rows);
    }

    /// <summary>A file with no title and no row says no days: neither end is guessed.</summary>
    [Fact]
    public void AnUploadOfAFileThatCoversNoDays_SaysNone()
    {
        var upload = DhlUpload.Record("bos.xls", 0, 0, 0, 0, [], Cutoff, range: null);

        Assert.Equal((null, null), (upload.RangeFrom, upload.RangeTo));
    }
}
