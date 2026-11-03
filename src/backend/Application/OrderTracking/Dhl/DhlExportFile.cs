using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using ExcelDataReader;
using ExcelDataReader.Exceptions;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Dhl;

/// <summary>Why a row of DHL's report that carries a tracking number is no parcel.</summary>
public enum DhlUnreadReason
{
    /// <summary><c>GONDERI TARIHI</c> is blank, <c>-</c> or no day.</summary>
    NoShipDay = 1,

    /// <summary><c>ALICI ADI</c> is blank.</summary>
    NoRecipient = 2,

    /// <summary><c>KAPIDA TAHSILAT BEDELI</c> is text that is no amount, or a negative one.</summary>
    BadAmount = 3,

    /// <summary>A delivered, return-started or returned day is there but is no day (not blank, not <c>-</c>).</summary>
    BadDay = 4,

    /// <summary><c>GONDERI NO</c> is text that is not all digits, on a row that carries a ship day or a recipient.</summary>
    BadTrackingNumber = 5,
}

/// <summary>A row of DHL's report that holds a tracking number but could not be read as a parcel, named so the person sees it.</summary>
/// <param name="RowNumber">The sheet's row, 1-based, as Excel numbers it.</param>
/// <param name="TrackingNumber"><c>GONDERI NO</c> of the row, as written (trimmed).</param>
/// <param name="Reason">What kept the row from being a parcel.</param>
/// <param name="ShippedOn">
/// <c>GONDERI TARIHI</c> when it could be read — every reason but <see cref="DhlUnreadReason.NoShipDay"/>, and a garbled
/// number's row only when it carries a day — so a row shipped on or before the cutoff is skipped like any other.
/// </param>
public sealed record DhlUnreadRow(int RowNumber, string TrackingNumber, DhlUnreadReason Reason, DateOnly? ShippedOn);

/// <summary>What a DHL report held: the parcels it read, and the rows with a tracking number it could not.</summary>
public sealed record DhlExportSheet(IReadOnlyList<DhlParcelData> Parcels, IReadOnlyList<DhlUnreadRow> Unread);

/// <summary>
/// DHL's "Gönderi Takip Raporu" — the shipment export a person downloads from DHL's portal, <c>.xls</c> or <c>.xlsx</c> —
/// read into parcels.
/// </summary>
/// <remarks>
/// <para>The title row above the header, the column order and the ~25 empty columns after the last header are DHL's to
/// change: the header row is found by its cells and every column by its name, never by its letter.</para>
/// <para>The old <c>.xls</c> hands dates and amounts over as text (<c>31.10.2026</c>, <c>19,75</c>), an <c>.xlsx</c> as
/// dates and numbers; both read the same.</para>
/// <para>No row drops out unseen — a parcel that left must never look unsent. A row with a <c>GONDERI NO</c> is a
/// parcel or is named in <see cref="DhlExportSheet.Unread"/> with its row number and reason, a number that is not all
/// digits included when the row carries a ship day or a recipient. Only the rows that are no parcel are passed over: a
/// blank row, a row without a number, a footer or note line (text where the number goes, and no day or recipient).</para>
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

    /// <summary>A door amount is money, <c>decimal(18,2)</c> in the table; a number past it is no amount.</summary>
    private const decimal AmountCeiling = 1e16m;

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

    /// <summary>Turkish numbers — <c>1.500,50</c> — without depending on culture data the host may not carry.</summary>
    private static readonly NumberFormatInfo Turkish = new()
    {
        NumberGroupSeparator = ".",
        NumberDecimalSeparator = ",",
    };

    static DhlExportFile()
    {
        // A BIFF .xls names its text by a Windows code page (1254 for Turkish); .NET carries none beyond UTF-8
        // and Latin-1 until the provider is registered.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Reads the report's first sheet: every parcel in the file's order, and every row it could not make one of.</summary>
    /// <returns>The sheet, or <see cref="OrderTrackingErrors.DhlUnreadable"/> when the stream is no workbook or no DHL report.</returns>
    public static Result<DhlExportSheet> Read(Stream content)
    {
        try
        {
            using var reader = ExcelReaderFactory.CreateReader(content);

            var row = 0;
            var columns = FindHeaderRow(reader, ref row);
            if (columns is null)
            {
                return Result.Failure<DhlExportSheet>(OrderTrackingErrors.DhlUnreadable);
            }

            var parcels = new List<DhlParcelData>();
            var unread = new List<DhlUnreadRow>();
            while (reader.Read())
            {
                row++;
                switch (ReadRow(reader, columns, row))
                {
                    case DhlParcelData parcel:
                        parcels.Add(parcel);
                        break;
                    case DhlUnreadRow skipped:
                        unread.Add(skipped);
                        break;
                }
            }

            return Result.Success(new DhlExportSheet(parcels, unread));
        }
        catch (Exception e)
            when (e
                    is ExcelReaderException
                        or InvalidDataException
                        or IOException
                        or XmlException
                        or NotSupportedException
            )
        {
            // Not a workbook, damaged, password-protected: the caller's answer is the same. Anything else is a bug
            // of ours and surfaces as one.
            return Result.Failure<DhlExportSheet>(OrderTrackingErrors.DhlUnreadable);
        }
    }

    /// <summary>
    /// Moves the reader to DHL's header row — within the first rows, the one holding the ship-day and tracking-number
    /// headers — and returns its column of each header; <paramref name="row"/> ends as that row, 1-based. Null when there
    /// is none, or a column the panel needs is missing.
    /// </summary>
    private static Dictionary<string, int>? FindHeaderRow(IExcelDataReader reader, ref int row)
    {
        while (row < HeaderSearchRows && reader.Read())
        {
            row++;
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

    /// <summary>The row as a <see cref="DhlParcelData"/>, as a <see cref="DhlUnreadRow"/>, or null when it is no data row.</summary>
    private static object? ReadRow(IExcelDataReader reader, Dictionary<string, int> columns, int rowNumber)
    {
        object? Cell(string header) =>
            columns.TryGetValue(header, out var column) && column < reader.FieldCount ? reader.GetValue(column) : null;

        string Text(string header) => TextOf(Cell(header));

        string? TextOrNull(string header) => Text(header) is { Length: > 0 } text ? text : null;

        var trackingNumber = Text(TrackingNumberHeader);
        if (trackingNumber.Length == 0)
        {
            return null;
        }

        // Read before anything is judged, so a row that is no parcel still says when it left.
        var shippedOn = TryDay(Cell(ShippedOnHeader), out var day) ? day : null;

        DhlUnreadRow Unread(DhlUnreadReason reason) => new(rowNumber, trackingNumber, reason, shippedOn);

        if (!trackingNumber.All(char.IsAsciiDigit))
        {
            // A footer or a note has text where the number goes and nothing else; a parcel with a garbled number
            // still carries its ship day or its recipient.
            var carriesParcel = Text(ShippedOnHeader) is not ("" or "-") || Text(RecipientHeader).Length > 0;
            return carriesParcel ? Unread(DhlUnreadReason.BadTrackingNumber) : null;
        }

        if (shippedOn is null)
        {
            return Unread(DhlUnreadReason.NoShipDay);
        }

        var recipient = Text(RecipientHeader);
        if (recipient.Length == 0)
        {
            return Unread(DhlUnreadReason.NoRecipient);
        }

        if (!TryAmount(Cell(DoorAmountHeader), out var doorAmount))
        {
            return Unread(DhlUnreadReason.BadAmount);
        }

        if (
            !TryDay(Cell(DeliveredOnHeader), out var deliveredOn)
            || !TryDay(Cell(ReturnStartedOnHeader), out var returnStartedOn)
            || !TryDay(Cell(ReturnedOnHeader), out var returnedOn)
        )
        {
            return Unread(DhlUnreadReason.BadDay);
        }

        return new DhlParcelData(
            trackingNumber,
            shippedOn.Value,
            TextOrNull(ReferenceHeader),
            recipient,
            Text(CityHeader),
            doorAmount,
            Text(StatusTextHeader),
            Text(ShortStatusHeader),
            deliveredOn,
            returnStartedOn,
            returnedOn,
            TextOrNull(SourceHeader)
        );
    }

    /// <summary>A cell's text, trimmed; a number cell (a tracking number typed as one) reads without an exponent.</summary>
    private static string TextOf(object? cell) =>
        cell switch
        {
            null => string.Empty,
            string text => text.Trim(),
            double number when double.IsInteger(number) && Math.Abs(number) < 1e15 => number.ToString(
                "F0",
                CultureInfo.InvariantCulture
            ),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture).Trim(),
            _ => cell.ToString()?.Trim() ?? string.Empty,
        };

    /// <summary>
    /// A date cell, or <c>dd.MM.yyyy</c> text. Blank and <c>-</c> are no day (<paramref name="day"/> null, true);
    /// anything else that is no day is false — a day was written and could not be read.
    /// </summary>
    private static bool TryDay(object? cell, out DateOnly? day)
    {
        day = null;
        switch (cell)
        {
            case null:
                return true;
            case DateTime date:
                day = DateOnly.FromDateTime(date);
                return true;
            case string text:
                var trimmed = text.Trim();
                if (trimmed.Length == 0 || trimmed == "-")
                {
                    return true;
                }

                if (
                    DateTime.TryParseExact(
                        trimmed,
                        DayFormats,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out var parsed
                    )
                )
                {
                    day = DateOnly.FromDateTime(parsed);
                    return true;
                }

                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// A number cell, or Turkish text (<c>1.500</c>, <c>19,75</c>, <c>1.500,50</c>). Blank and <c>-</c> are 0; text that is
    /// no amount, a negative amount and a number past money are false — never a quiet 0, which would read as "nothing to
    /// collect at the door".
    /// </summary>
    private static bool TryAmount(object? cell, out decimal amount)
    {
        amount = 0m;
        switch (cell)
        {
            case null:
                return true;
            case double number:
                if (!double.IsFinite(number) || Math.Abs(number) >= (double)AmountCeiling)
                {
                    return false;
                }

                amount = Math.Round((decimal)number, 2);
                return amount >= 0m;
            case string text:
                var trimmed = text.Trim();
                if (trimmed.Length == 0 || trimmed == "-")
                {
                    return true;
                }

                // "1500.50": a dot that groups no thousands is a decimal point.
                var parsed = TurkishAmount().IsMatch(trimmed)
                    ? decimal.TryParse(trimmed, NumberStyles.Number, Turkish, out amount)
                    : decimal.TryParse(
                        trimmed,
                        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,
                        out amount
                    );
                return parsed && amount >= 0m && amount < AmountCeiling;
            default:
                return false;
        }
    }

    /// <summary>Digits grouped by dots in threes or not at all, a comma before the decimals: <c>1.500</c>, <c>19,75</c>.</summary>
    [GeneratedRegex(@"^-?([0-9]{1,3}(\.[0-9]{3})+|[0-9]+)(,[0-9]+)?$")]
    private static partial Regex TurkishAmount();
}
