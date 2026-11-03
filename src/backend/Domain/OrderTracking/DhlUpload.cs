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

    /// <summary>The data rows the file held.</summary>
    public int Rows { get; private set; }

    /// <summary>Rows whose parcel tied itself to an order this time.</summary>
    public int Tied { get; private set; }

    /// <summary>Rows whose parcel was tied already and was updated from the row.</summary>
    public int Updated { get; private set; }

    /// <summary>Rows whose parcel waits for a person.</summary>
    public int Waiting { get; private set; }

    /// <summary>Rows shipped on or before the cutoff day, not processed.</summary>
    public int Skipped { get; private set; }

    /// <summary>The cutoff as it stood for this upload: a row shipped on this day or before is skipped.</summary>
    public DateOnly LastRefusedShipDay { get; private set; }

    private DhlUpload() { }

    public static DhlUpload Record(
        string fileName,
        int rows,
        int tied,
        int updated,
        int waiting,
        int skipped,
        DateOnly lastRefusedShipDay
    ) =>
        new()
        {
            FileName = OrderText.Clean(fileName, FileNameMaxLength) ?? string.Empty,
            Rows = rows,
            Tied = tied,
            Updated = updated,
            Waiting = waiting,
            Skipped = skipped,
            LastRefusedShipDay = lastRefusedShipDay,
        };
}
