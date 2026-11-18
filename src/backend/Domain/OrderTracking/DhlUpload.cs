namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// One upload of DHL's shipment export, as the Kargolar page sums it up: what the file held and what became of its rows.
/// Who uploaded it and when are the row's <see cref="BaseAuditableEntity{T}.CreatedBy"/> and
/// <see cref="BaseAuditableEntity{T}.Created"/>.
/// </summary>
public sealed class DhlUpload : BaseAuditableEntity<int>, ITenantEntity
{
    /// <summary>A Windows file name's longest path.</summary>
    public const int FileNameMaxLength = 260;

    public int TenantId { get; set; }

    /// <summary>The file's name as the user picked it.</summary>
    public string FileName { get; private set; } = string.Empty;

    /// <summary>The data rows the file held, a tracking number it carries twice counted once — one parcel.</summary>
    public int Rows { get; private set; }

    /// <summary>Parcels that tied themselves to an order this time — one the upload tied and a later row updated included.</summary>
    public int Tied { get; private set; }

    /// <summary>Parcels that were tied already and were updated from their row.</summary>
    public int Updated { get; private set; }

    /// <summary>Parcels that wait for a person.</summary>
    public int Waiting { get; private set; }

    /// <summary>Parcels a person had set aside (<see cref="DhlWaitReason.Dismissed"/>): brought up to date, and left alone.</summary>
    public int Dismissed { get; private set; }

    /// <summary>Rows shipped on or before the cutoff day, not processed.</summary>
    public int Skipped { get; private set; }

    /// <summary>Rows that carry a tracking number but could not be read as a parcel — each named in <see cref="UnreadTrackingNumbers"/>.</summary>
    public int Unreadable { get; private set; }

    /// <summary>
    /// The tracking number of each row that could not be read, in the file's order: a parcel that left must never look
    /// unsent, so the summary names what it could not take.
    /// </summary>
    public List<string> UnreadTrackingNumbers { get; private set; } = [];

    /// <summary>The cutoff as it stood for this upload: a row shipped on this day or before is skipped.</summary>
    public DateOnly LastRefusedShipDay { get; private set; }

    /// <summary>
    /// The first day the report covered (<see cref="DhlReportRange"/>) — null with <see cref="RangeTo"/> for a file that
    /// named none, and for an upload older than the journal. The table holds both or neither, the first not after the last
    /// (<c>CK_DhlUploads_Range</c>).
    /// </summary>
    public DateOnly? RangeFrom { get; private set; }

    /// <summary>The last day the report covered; see <see cref="RangeFrom"/>.</summary>
    public DateOnly? RangeTo { get; private set; }

    private DhlUpload() { }

    /// <summary>
    /// The upload's summary. <see cref="Rows"/> is summed from its parts — tied, updated, waiting, dismissed, skipped and unreadable —
    /// so no row is left out of the count. <paramref name="range"/> is the days the report covered, or null when it named
    /// none.
    /// </summary>
    public static DhlUpload Record(
        string fileName,
        int tied,
        int updated,
        int waiting,
        int skipped,
        IReadOnlyList<string> unreadTrackingNumbers,
        DateOnly lastRefusedShipDay,
        DhlReportRange? range,
        int dismissed = 0
    ) =>
        new()
        {
            FileName = OrderText.Clean(fileName, FileNameMaxLength) ?? string.Empty,
            Rows = tied + updated + waiting + dismissed + skipped + unreadTrackingNumbers.Count,
            Tied = tied,
            Updated = updated,
            Waiting = waiting,
            Dismissed = dismissed,
            Skipped = skipped,
            Unreadable = unreadTrackingNumbers.Count,
            UnreadTrackingNumbers = [.. unreadTrackingNumbers],
            LastRefusedShipDay = lastRefusedShipDay,
            RangeFrom = range?.From,
            RangeTo = range?.To,
        };
}
