using ClosedXML.Excel;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// DHL's "Gönderi Takip Raporu" read into parcels: columns found by their header, days and amounts read whether the
/// workbook holds them as dates and numbers or as text, anything that is not DHL's report refused.
/// </summary>
public class DhlExportFileTests
{
    private static readonly string[] Headers =
    [
        "GONDERI TARIHI",
        "GONDERI NO",
        "FATURA SERI",
        "FATURA NO",
        "REFERANS NO",
        "IRSALIYE NO",
        "GONDERICI ADI",
        "ALICI ADI",
        "ALICI ADRES",
        "CIKIS SUBESI",
        "VARIS SUBESI",
        "VARIS IL",
        "FATURA TIPI",
        "ODEME SEKLI",
        "ADET",
        "KGDESI",
        "ICERIK",
        "CINSI",
        "KDV",
        "TOPLAM",
        "KAPIDA TAHSILAT BEDELI",
        "MAL BEDELLI",
        "MAL BEDELI TAHSIL DURUMU",
        "MAL BEDELI ODEME SEKLI",
        "HAT SEKLI",
        "SON DEVIR ACIKLAMA",
        "IADE DONUS TARIHI",
        "IADE TESLIM TARIHI",
        "TESLIM SUBESI",
        "TESLIM ALAN",
        "TESLIM TARIHI",
        "TESLIM_SAATI",
        "GONDERI DURUM ACIKLAMA",
        "GONDERI KISA ACIKLAMA",
        "GONDERI VERI KAYNAGI",
        "GONDERI ACIKLAMA",
        "EK TAKIP KODU",
    ];

    private static DateTime Day(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Unspecified);

    private static readonly DhlParcelData Delivered = new(
        "425054325212",
        new DateOnly(2026, 10, 31),
        "RF100725938",
        "MEDİNE AYDINOĞLU",
        "BURSA",
        0m,
        "Teslim Edildi",
        "Teslim",
        new DateOnly(2026, 11, 2),
        null,
        null,
        "SUBE.NET"
    );

    /// <summary>A row as the report writes it; any column not named here is empty.</summary>
    private static Dictionary<string, object?> RowOf(
        string trackingNumber = "425054325212",
        object? shippedOn = null,
        string? reference = "RF100725938",
        string name = "MEDİNE AYDINOĞLU",
        string city = "BURSA",
        object? doorAmount = null,
        string sentence = "Teslim Edildi",
        string shortWord = "Teslim",
        object? deliveredOn = null,
        object? returnStartedOn = null,
        object? returnedOn = null,
        string? source = "SUBE.NET"
    ) =>
        new()
        {
            ["GONDERI TARIHI"] = shippedOn ?? Day(2026, 10, 31),
            ["GONDERI NO"] = trackingNumber,
            ["REFERANS NO"] = reference,
            ["ALICI ADI"] = name,
            ["VARIS IL"] = city,
            ["KAPIDA TAHSILAT BEDELI"] = doorAmount,
            ["GONDERI DURUM ACIKLAMA"] = sentence,
            ["GONDERI KISA ACIKLAMA"] = shortWord,
            ["TESLIM TARIHI"] = deliveredOn ?? Day(2026, 11, 2),
            ["IADE DONUS TARIHI"] = returnStartedOn,
            ["IADE TESLIM TARIHI"] = returnedOn,
            ["GONDERI VERI KAYNAGI"] = source,
        };

    private static Dictionary<string, object?> OnItsWay(string trackingNumber, string name) =>
        RowOf(
            trackingNumber,
            Day(2026, 11, 1),
            "IK-680901-2822-1",
            name,
            "AFYON",
            1500d,
            "Dağıtımda",
            "Yolda",
            deliveredOn: "-",
            source: "SUBE.NET-TRENDYOL_MP"
        );

    /// <summary>
    /// Builds DHL's layout: a title row, the header row, then the data rows. A string is a text cell, a
    /// <see cref="DateTime"/> a date cell, a double a number cell, <c>null</c> an empty cell.
    /// </summary>
    private static MemoryStream Workbook(IReadOnlyList<string> headers, params Dictionary<string, object?>[] rows)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Sheet1");
        sheet.Cell(1, 1).Value = "1.10.2026 ile 2.11.2026 Arası Gönderi Takip Raporu";
        for (var c = 0; c < headers.Count; c++)
        {
            sheet.Cell(2, c + 1).Value = headers[c];
        }

        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < headers.Count; c++)
            {
                if (!rows[r].TryGetValue(headers[c], out var value) || value is null)
                {
                    continue;
                }

                var cell = sheet.Cell(r + 3, c + 1);
                switch (value)
                {
                    case DateTime day:
                        cell.Value = day;
                        break;
                    case double number:
                        cell.Value = number;
                        break;
                    default:
                        cell.Value = (string)value;
                        break;
                }
            }
        }

        var stream = new MemoryStream();
        book.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static IReadOnlyList<DhlParcelData> Parcels(MemoryStream stream)
    {
        var result = DhlExportFile.Read(stream);
        Assert.True(result.IsSuccess, result.Error.Code);
        return result.Value;
    }

    [Fact]
    public void ARealShapedReport_ReadsEveryParcel()
    {
        using var file = Workbook(Headers, RowOf(), OnItsWay("425054325213", "AYŞE YILMAZ"), OnItsWay("425054325214", "ALİ VELİ"));

        var parcels = Parcels(file);

        Assert.Equal(3, parcels.Count);
        Assert.Equal(Delivered, parcels[0]);
        Assert.Equal(
            new DhlParcelData(
                "425054325213",
                new DateOnly(2026, 11, 1),
                "IK-680901-2822-1",
                "AYŞE YILMAZ",
                "AFYON",
                1500m,
                "Dağıtımda",
                "Yolda",
                null,
                null,
                null,
                "SUBE.NET-TRENDYOL_MP"
            ),
            parcels[1]
        );
    }

    [Fact]
    public void ColumnsAreFoundByName_NotByPlace()
    {
        var shuffled = Headers.Reverse().ToArray();
        using var file = Workbook(shuffled, RowOf(), OnItsWay("425054325213", "AYŞE YILMAZ"));

        var parcels = Parcels(file);

        Assert.Equal(2, parcels.Count);
        Assert.Equal(Delivered, parcels[0]);
        Assert.Equal("AYŞE YILMAZ", parcels[1].RecipientName);
    }

    [Fact]
    public void HeadersAreMatchedTrimmedAndWithoutRegardToCase()
    {
        string Loose(string header) => header == "GONDERI NO" ? "  gonderi no " : header.ToLowerInvariant();
        var loose = Headers.Select(Loose).ToArray();
        var row = RowOf().ToDictionary(p => Loose(p.Key), p => p.Value);
        using var file = Workbook(loose, row);

        Assert.Equal(Delivered, Parcels(file).Single());
    }

    [Fact]
    public void DashesAndBlanks_AreNoDay_AndNoAmount()
    {
        using var file = Workbook(
            Headers,
            RowOf(deliveredOn: "-", returnStartedOn: "-", returnedOn: "", doorAmount: null, reference: null, source: null)
        );

        var parcel = Parcels(file).Single();

        Assert.Null(parcel.DeliveredOn);
        Assert.Null(parcel.ReturnStartedOn);
        Assert.Null(parcel.ReturnedOn);
        Assert.Equal(0m, parcel.DoorAmount);
        Assert.Null(parcel.Reference);
        Assert.Null(parcel.Source);
    }

    [Theory]
    [InlineData("1.500", 1500)]
    [InlineData("19,75", 19.75)]
    [InlineData("3000", 3000)]
    [InlineData("1.500,50", 1500.5)]
    [InlineData("-", 0)]
    public void TurkishAmountText_IsReadAsMoney(string text, double expected)
    {
        using var file = Workbook(Headers, RowOf(doorAmount: text));

        Assert.Equal((decimal)expected, Parcels(file).Single().DoorAmount);
    }

    [Fact]
    public void AnAmountInANumberCell_IsReadAsMoney()
    {
        using var file = Workbook(Headers, RowOf(doorAmount: 3000d), OnItsWay("425054325213", "AYŞE YILMAZ"));

        var parcels = Parcels(file);

        Assert.Equal(3000m, parcels[0].DoorAmount);
        Assert.Equal(1500m, parcels[1].DoorAmount);
    }

    [Fact]
    public void DaysAsTextOrAsDates_ReadTheSame()
    {
        using var asDates = Workbook(
            Headers,
            RowOf(
                shippedOn: Day(2026, 10, 31),
                deliveredOn: Day(2026, 11, 2),
                returnStartedOn: Day(2026, 11, 1)
            )
        );
        using var asText = Workbook(
            Headers,
            RowOf(shippedOn: "31.10.2026", deliveredOn: "02.11.2026", returnStartedOn: "1.11.2026")
        );

        var fromDates = Parcels(asDates).Single();
        var fromText = Parcels(asText).Single();

        Assert.Equal(fromDates, fromText);
        Assert.Equal(new DateOnly(2026, 10, 31), fromText.ShippedOn);
        Assert.Equal(new DateOnly(2026, 11, 1), fromText.ReturnStartedOn);
    }

    [Fact]
    public void ARowWhoseTrackingNumberIsNotAllDigits_IsNoParcel()
    {
        using var file = Workbook(Headers, RowOf(), RowOf(trackingNumber: ""), RowOf(trackingNumber: "TOPLAM"));

        Assert.Single(Parcels(file));
    }

    [Fact]
    public void ARowWithoutAShipDayOrAName_IsSkipped()
    {
        using var file = Workbook(
            Headers,
            RowOf(),
            RowOf(trackingNumber: "425054325213", shippedOn: "-"),
            RowOf(trackingNumber: "425054325214", name: "  ")
        );

        Assert.Equal(Delivered, Parcels(file).Single());
    }

    [Fact]
    public void EveryTextIsTrimmed()
    {
        using var file = Workbook(
            Headers,
            RowOf(
                trackingNumber: " 425054325212 ",
                name: "  MEDİNE AYDINOĞLU ",
                city: " BURSA ",
                sentence: " Teslim Edildi ",
                shortWord: "Teslim ",
                reference: " RF100725938 ",
                source: " SUBE.NET "
            )
        );

        Assert.Equal(Delivered, Parcels(file).Single());
    }

    [Fact]
    public void AWorkbookWithoutDhlHeaders_IsRefused()
    {
        using var file = Workbook(
            ["Ad", "Soyad"],
            new Dictionary<string, object?> { ["Ad"] = "Ayşe", ["Soyad"] = "Yılmaz" }
        );

        var result = DhlExportFile.Read(file);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderTrackingErrors.DhlUnreadable, result.Error);
    }

    [Fact]
    public void AReportMissingARequiredColumn_IsRefused()
    {
        using var file = Workbook(Headers.Where(h => h != "VARIS IL").ToArray(), RowOf());

        Assert.Equal(OrderTrackingErrors.DhlUnreadable, DhlExportFile.Read(file).Error);
    }

    [Fact]
    public void AReportWithoutTheOptionalColumns_StillReads()
    {
        string[] required =
        [
            "GONDERI TARIHI",
            "GONDERI NO",
            "ALICI ADI",
            "VARIS IL",
            "KAPIDA TAHSILAT BEDELI",
            "GONDERI DURUM ACIKLAMA",
        ];
        using var file = Workbook(required, RowOf(doorAmount: 250d));

        var parcel = Parcels(file).Single();

        Assert.Equal(250m, parcel.DoorAmount);
        Assert.Equal("", parcel.ShortStatus);
        Assert.Null(parcel.Reference);
        Assert.Null(parcel.DeliveredOn);
        Assert.Null(parcel.Source);
    }

    [Fact]
    public void BytesThatAreNoWorkbook_AreRefused()
    {
        var bytes = new byte[512];
        new Random(7).NextBytes(bytes);
        using var file = new MemoryStream(bytes);

        var result = DhlExportFile.Read(file);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderTrackingErrors.DhlUnreadable, result.Error);
    }

    [Fact]
    public void AnEmptyStream_IsRefused()
    {
        using var file = new MemoryStream();

        Assert.Equal(OrderTrackingErrors.DhlUnreadable, DhlExportFile.Read(file).Error);
    }
}
