using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>What the server holds about reading DHL's shipment export: the cutoff day and how far a match may reach.</summary>
public sealed class DhlExportOptions
{
    public const string SectionName = "DhlExport";

    /// <summary>
    /// The last day whose DHL rows are refused: a parcel shipped on or before it is not taken, because its order was
    /// handled before the panel read DHL's export. Production uses this default (nothing shipped before 5 Nov is read);
    /// the test sites move it back so their sample exports are readable.
    /// </summary>
    public DateOnly LastRefusedShipDay { get; init; } = new(2026, 11, 4);

    /// <summary>How many days apart a parcel's shipping day and its order's day can be and still be tied.</summary>
    [Range(1, 365)]
    public int MatchWindowDays { get; init; } = 60;
}
