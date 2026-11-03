using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>
/// DHL's "Gönderi Takip Raporu" — the shipment export a person downloads from DHL's portal, <c>.xls</c> or <c>.xlsx</c> —
/// read into parcels.
/// </summary>
/// <remarks>
/// <para>The title row above the header, the column order and the ~25 empty columns after the last header are DHL's to
/// change: the header row is found by its cells and every column by its name, never by its letter.</para>
/// <para>The old <c>.xls</c> hands dates and amounts over as text (<c>31.10.2026</c>, <c>19,75</c>), an <c>.xlsx</c> as
/// dates and numbers; both read the same. A row that is no parcel — no tracking number of digits, no ship day, no
/// recipient, an amount that is no number — is skipped, and the caller reads the gap between rows read and parcels.</para>
/// </remarks>
public static partial class DhlExportFile
{
    private const string ShippedOnHeader = "GONDERI TARIHI";
    private const string TrackingNumberHeader = "GONDERI NO";
    private const string ReferenceHeader = "REFERANS NO";
    private const string RecipientHeader = "ALICI ADI";
    private const string CityHeader = "VARIS IL";
    private const string DoorAmountHeader = "KAPIDA TAHSILAT BEDELI";
    private const string StatusTextHeader = "GONDERI DURUM ACIKLAMA";
    private const string ShortStatusHeader = "GONDERI KISA ACIKLAMA";
    private const string DeliveredOnHeader = "TESLIM TARIHI";
    private const string ReturnStartedOnHeader = "IADE DONUS TARIHI";
    private const string ReturnedOnHeader = "IADE TESLIM TARIHI";
    private const string SourceHeader = "GONDERI VERI KAYNAGI";

    /// <summary>The header row sits under a title; DHL's has one, so ten rows leave room for a few more.</summary>
    private const int HeaderSearchRows = 10;

    private static readonly string[] RequiredHeaders =
    [
        ShippedOnHeader,
        TrackingNumberHeader,
        RecipientHeader,
        CityHeader,
        DoorAmountHeader,
        StatusTextHeader,
    ];

    private static readonly string[] DayFormats =
    [
        "d.M.yyyy",
        "d.M.yyyy H:mm",
        "d.M.yyyy H:mm:ss",
        "yyyy-MM-dd",
        "yyyy-MM-dd H:mm:ss",
    ];

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    static DhlExportFile()
    {
        // A BIFF .xls names its text by a Windows code page (1254 for Turkish); .NET carries none beyond UTF-8
        // and Latin-1 until the provider is registered.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Reads every parcel of the report's first sheet, in the file's order.</summary>
    /// <returns>The parcels, or <see cref="OrderTrackingErrors.DhlUnreadable"/> when the stream is no workbook or no DHL report.</returns>
    public static Result<IReadOnlyList<DhlParcelData>> Read(Stream content)
    {
        try
        {
            using var reader = ExcelReaderFactory.CreateReader(content);

            var columns = FindHeaderRow(reader);
            if (columns is null)
            {
                return Result.Failure<IReadOnlyList<DhlParcelData>>(OrderTrackingErrors.DhlUnreadable);
            }

            var parcels = new List<DhlParcelData>();
            while (reader.Read())
            {
                if (ParcelOf(reader, columns) is { } parcel)
                {
                    parcels.Add(parcel);
                }
            }

            return Result.Success<IReadOnlyList<DhlParcelData>>(parcels);
        }
        catch (Exception)
        {
            // Whatever the reader says (not a workbook, damaged, password-protected), the caller's answer is the same.
            return Result.Failure<IReadOnlyList<DhlParcelData>>(OrderTrackingErrors.DhlUnreadable);
        }
    }

    /// <summary>
    /// Moves the reader to DHL's header row — within the first rows, the one holding the ship-day and tracking-number
    /// headers — and returns its column of each header. Null when there is none, or a column the panel needs is missing.
    /// </summary>
    private static Dictionary<string, int>? FindHeaderRow(IExcelDataReader reader)
    {
        for (var row = 0; row < HeaderSearchRows && reader.Read(); row++)
        {
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var column = 0; column < reader.FieldCount; column++)
            {
                if (TextOf(reader.GetValue(column)) is { Length: > 0 } header)
                {
                    columns.TryAdd(header, column);
                }
            }

            if (columns.ContainsKey(ShippedOnHeader) && columns.ContainsKey(TrackingNumberHeader))
            {
                return RequiredHeaders.All(columns.ContainsKey) ? columns : null;
            }
        }

        return null;
    }

    private static DhlParcelData? ParcelOf(IExcelDataReader reader, Dictionary<string, int> columns)
    {
        object? Cell(string header) =>
            columns.TryGetValue(header, out var column) && column < reader.FieldCount ? reader.GetValue(column) : null;

        string Text(string header) => TextOf(Cell(header));

        string? TextOrNull(string header) => Text(header) is { Length: > 0 } text ? text : null;

        var trackingNumber = Text(TrackingNumberHeader);
        if (trackingNumber.Length == 0 || !trackingNumber.All(char.IsAsciiDigit))
        {
            return null;
        }

        var recipient = Text(RecipientHeader);
        if (DayOf(Cell(ShippedOnHeader)) is not { } shippedOn || recipient.Length == 0)
        {
            return null;
        }

        if (AmountOf(Cell(DoorAmountHeader)) is not { } doorAmount)
        {
            return null;
        }

        return new DhlParcelData(
            trackingNumber,
            shippedOn,
            TextOrNull(ReferenceHeader),
            recipient,
            Text(CityHeader),
            doorAmount,
            Text(StatusTextHeader),
            Text(ShortStatusHeader),
            DayOf(Cell(DeliveredOnHeader)),
            DayOf(Cell(ReturnStartedOnHeader)),
            DayOf(Cell(ReturnedOnHeader)),
            TextOrNull(SourceHeader)
        );
    }

    /// <summary>A cell's text, trimmed; a number cell (a tracking number typed as one) reads without an exponent.</summary>
    private static string TextOf(object? cell) =>
        cell switch
        {
            null => string.Empty,
            string text => text.Trim(),
            double number when double.IsInteger(number) && Math.Abs(number) < 1e15 =>
                number.ToString("F0", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture).Trim(),
            _ => cell.ToString()?.Trim() ?? string.Empty,
        };

    /// <summary>A date cell, or <c>dd.MM.yyyy</c> text; <c>-</c>, blank and anything else are no day.</summary>
    private static DateOnly? DayOf(object? cell) =>
        cell switch
        {
            DateTime day => DateOnly.FromDateTime(day),
            string text
                when DateTime.TryParseExact(
                    text.Trim(),
                    DayFormats,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var day
                ) => DateOnly.FromDateTime(day),
            _ => null,
        };

    /// <summary>
    /// A number cell, or Turkish text (<c>1.500</c>, <c>19,75</c>, <c>1.500,50</c>); blank and <c>-</c> are 0, and text
    /// that is no amount is null — never a quiet 0, which would read as "nothing to collect at the door".
    /// </summary>
    private static decimal? AmountOf(object? cell)
    {
        switch (cell)
        {
            case null:
                return 0m;
            case double number:
                return double.IsFinite(number) ? Math.Round((decimal)number, 2) : null;
            case string text:
                var trimmed = text.Trim();
                if (trimmed.Length == 0 || trimmed == "-")
                {
                    return 0m;
                }

                if (TurkishAmount().IsMatch(trimmed))
                {
                    return decimal.Parse(trimmed, NumberStyles.Number, Turkish);
                }

                // "1500.50": a dot that groups no thousands is a decimal point.
                return decimal.TryParse(trimmed, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var plain)
                    ? plain
                    : null;
            default:
                return null;
        }
    }

    /// <summary>Digits grouped by dots in threes or not at all, a comma before the decimals: <c>1.500</c>, <c>19,75</c>.</summary>
    [GeneratedRegex(@"^-?([0-9]{1,3}(\.[0-9]{3})+|[0-9]+)(,[0-9]+)?$")]
    private static partial Regex TurkishAmount();
}
