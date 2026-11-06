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

    /// <summary>
    /// A parcel a person set aside is a row of the file too: it is counted apart (not as waiting — the person stopped waiting
    /// for it), and the rows still add up to the file's.
    /// </summary>
    [Fact]
    public void AnUpload_CountsTheParcelsSetAsideApart_AndTheRowsStillAddUp()
    {
        var upload = DhlUpload.Record("GonderiTakip.xls", 1, 2, 3, 4, ["100000000001"], Cutoff, range: null, dismissed: 5);

        Assert.Equal((5, 3), (upload.Dismissed, upload.Waiting));
        Assert.Equal(1 + 2 + 3 + 4 + 1 + 5, upload.Rows);
    }

    /// <summary>A file with no title and no row says no days: neither end is guessed.</summary>
    [Fact]
    public void AnUploadOfAFileThatCoversNoDays_SaysNone()
    {
        var upload = DhlUpload.Record("bos.xls", 0, 0, 0, 0, [], Cutoff, range: null);

        Assert.Equal((null, null), (upload.RangeFrom, upload.RangeTo));
    }
}
