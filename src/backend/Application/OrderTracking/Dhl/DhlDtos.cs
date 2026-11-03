namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>A row of DHL's report that could not be read as a parcel, as the upload's summary names it.</summary>
/// <param name="RowNumber">The sheet's row, as Excel numbers it — known only in the answer to the upload itself.</param>
/// <param name="TrackingNumber"><c>GONDERI NO</c> of the row, as written.</param>
/// <param name="Reason">What kept the row from being a parcel — known only in the answer to the upload itself.</param>
public sealed record DhlUnreadRowDto(int? RowNumber, string TrackingNumber, DhlUnreadReason? Reason);

/// <summary>
/// One upload of DHL's export, summed up: what the file held and what became of its rows. <see cref="Rows"/> is
/// <see cref="Tied"/> + <see cref="Updated"/> + <see cref="Waiting"/> + <see cref="Skipped"/> + <see cref="Unreadable"/>.
/// </summary>
/// <param name="UploadedBy">The name of the person who uploaded it; null when the account is gone.</param>
/// <param name="Tied">Rows whose parcel tied itself to an order this time.</param>
/// <param name="Updated">Rows whose parcel was tied already, its order(s) updated from the row.</param>
/// <param name="Waiting">Rows whose parcel waits for a person.</param>
/// <param name="Skipped">Rows shipped on or before <paramref name="LastRefusedShipDay"/>, not processed.</param>
/// <param name="Unreadable">Rows with a tracking number that could not be read as a parcel, each in <paramref name="UnreadRows"/>.</param>
/// <param name="LastRefusedShipDay">The cutoff as it stood for this upload.</param>
public sealed record DhlUploadDto(
    int Id,
    DateTimeOffset UploadedAt,
    string? UploadedBy,
    string FileName,
    int Rows,
    int Tied,
    int Updated,
    int Waiting,
    int Skipped,
    int Unreadable,
    IReadOnlyList<DhlUnreadRowDto> UnreadRows,
    DateOnly LastRefusedShipDay
);
