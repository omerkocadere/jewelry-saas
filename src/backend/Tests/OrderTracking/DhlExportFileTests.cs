using System.Text;
using ClosedXML.Excel;
using KuyumSmart.Application.OrderTracking.Dhl;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// DHL's "Gönderi Takip Raporu" read into parcels: columns found by their header, days and amounts read whether the
/// workbook holds them as dates and numbers or as text, a row with a tracking number that is no parcel named and never
/// dropped, anything that is not DHL's report refused. Every name, number and reference here is invented.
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

    private static readonly DhlParcelData Delivered = new(
        "100000000001",
        new DateOnly(2026, 10, 31),
        "RF100000001",
        "AYŞE KARACA",
        "BURSA",
        0m,
        "Teslim Edildi",
        "Teslim",
        new DateOnly(2026, 11, 2),
        null,
        null,
        "SUBE.NET"
    );

    private static DateTime Day(int year, int month, int day) =>
        new(year, month, day, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>The ship day <see cref="RowOf"/> writes unless told otherwise — what an unread row still says it left on.</summary>
    private static readonly DateOnly October31 = new(2026, 10, 31);

    /// <summary>A row as the report writes it; any column not named here is empty.</summary>
    private static Dictionary<string, object?> RowOf(
        object? trackingNumber = null,
        object? shippedOn = null,
        string? reference = "RF100000001",
        string name = "AYŞE KARACA",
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
            ["GONDERI NO"] = trackingNumber ?? "100000000001",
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
            "IK-100001-0001-1",
            name,
            "AFYON",
            1500d,
            "Dağıtımda",
            "Yolda",
            deliveredOn: "-",
            source: "SUBE.NET-TRENDYOL_MP"
        );

    private static Dictionary<string, object?> Blank() => [];

    /// <summary>DHL's own title, as its report's first row says it.</summary>
    private const string Title = "1.10.2026 ile 2.11.2026 Arası Gönderi Takip Raporu";

    /// <summary>
    /// Builds DHL's layout: a title in row 1 (none when <paramref name="title"/> is null), the header row (row 2 unless
    /// <paramref name="headerRow"/> says otherwise), then the data rows. A string is a text cell, a
    /// <see cref="DateTime"/> a date cell, a double a number cell, <c>null</c> an empty cell.
    /// </summary>
    private static MemoryStream Workbook(
        IReadOnlyList<string> headers,
        IEnumerable<Dictionary<string, object?>> rows,
        int headerRow = 2,
        Action<XLWorkbook>? more = null,
        string? title = Title
    )
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Sheet1");
        if (title is not null)
        {
            sheet.Cell(1, 1).Value = title;
        }
        for (var c = 0; c < headers.Count; c++)
        {
            sheet.Cell(headerRow, c + 1).Value = headers[c];
        }

        var r = headerRow;
        foreach (var row in rows)
        {
            r++;
            for (var c = 0; c < headers.Count; c++)
            {
                if (!row.TryGetValue(headers[c], out var value) || value is null)
                {
                    continue;
                }

                var cell = sheet.Cell(r, c + 1);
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

        more?.Invoke(book);
        var stream = new MemoryStream();
        book.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static MemoryStream Workbook(IReadOnlyList<string> headers, params Dictionary<string, object?>[] rows) =>
        Workbook(headers, rows.AsEnumerable());

    private static DhlExportSheet Sheet(MemoryStream stream)
    {
        var result = DhlExportFile.Read(stream);
        Assert.True(result.IsSuccess, result.Error.Code);
        return result.Value;
    }

    private static IReadOnlyList<DhlParcelData> Parcels(MemoryStream stream)
    {
        var sheet = Sheet(stream);
        Assert.Empty(sheet.Unread);
        return sheet.Parcels;
    }

    [Fact]
    public void ARealShapedReport_ReadsEveryParcel()
    {
        using var file = Workbook(
            Headers,
            RowOf(),
            OnItsWay("100000000002", "FATMA ÇELİK"),
            OnItsWay("100000000003", "MEHMET ÖZTÜRK")
        );

        var parcels = Parcels(file);

        Assert.Equal(3, parcels.Count);
        Assert.Equal(Delivered, parcels[0]);
        Assert.Equal(
            new DhlParcelData(
                "100000000002",
                new DateOnly(2026, 11, 1),
                "IK-100001-0001-1",
                "FATMA ÇELİK",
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
        using var file = Workbook(shuffled, RowOf(), OnItsWay("100000000002", "FATMA ÇELİK"));

        var parcels = Parcels(file);

        Assert.Equal(2, parcels.Count);
        Assert.Equal(Delivered, parcels[0]);
        Assert.Equal("FATMA ÇELİK", parcels[1].RecipientName);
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
            RowOf(
                deliveredOn: "-",
                returnStartedOn: "-",
                returnedOn: "",
                doorAmount: null,
                reference: null,
                source: null
            )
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
    [InlineData("1500.50", 1500.5)]
    [InlineData("-", 0)]
    public void TurkishAmountText_IsReadAsMoney(string text, double expected)
    {
        using var file = Workbook(Headers, RowOf(doorAmount: text));

        Assert.Equal((decimal)expected, Parcels(file).Single().DoorAmount);
    }

    [Fact]
    public void AnAmountInANumberCell_IsReadAsMoney()
    {
        using var file = Workbook(Headers, RowOf(doorAmount: 3000d), OnItsWay("100000000002", "FATMA ÇELİK"));

        var parcels = Parcels(file);

        Assert.Equal(3000m, parcels[0].DoorAmount);
        Assert.Equal(1500m, parcels[1].DoorAmount);
    }

    [Fact]
    public void ATrackingNumberInANumberCell_IsReadAsItsDigits()
    {
        using var file = Workbook(Headers, RowOf(trackingNumber: 100000000001d));

        Assert.Equal(Delivered, Parcels(file).Single());
    }

    [Fact]
    public void DaysAsTextOrAsDates_ReadTheSame()
    {
        using var asDates = Workbook(
            Headers,
            RowOf(shippedOn: Day(2026, 10, 31), deliveredOn: Day(2026, 11, 2), returnStartedOn: Day(2026, 11, 1))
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
    public void ARowThatIsNoParcel_IsPassedOver()
    {
        // A blank row, a row with no tracking number, a totals line and a note: nothing a parcel left behind.
        using var file = Workbook(
            Headers,
            RowOf(),
            Blank(),
            RowOf(trackingNumber: ""),
            new Dictionary<string, object?> { ["GONDERI NO"] = "TOPLAM" },
            new Dictionary<string, object?>
            {
                ["GONDERI NO"] = "Not: rapor DHL portalindan alinmistir",
                ["GONDERI TARIHI"] = "-",
            }
        );

        var sheet = Sheet(file);

        Assert.Single(sheet.Parcels);
        Assert.Empty(sheet.Unread);
    }

    [Fact]
    public void EveryTextIsTrimmed()
    {
        using var file = Workbook(
            Headers,
            RowOf(
                trackingNumber: " 100000000001 ",
                name: "  AYŞE KARACA ",
                city: " BURSA ",
                sentence: " Teslim Edildi ",
                shortWord: "Teslim ",
                reference: " RF100000001 ",
                source: " SUBE.NET "
            )
        );

        Assert.Equal(Delivered, Parcels(file).Single());
    }

    // ─── A row with a tracking number that is no parcel is named, never dropped ──

    private static DhlExportSheet ReadWithOneBadRow(Dictionary<string, object?> bad)
    {
        // Title 1, header 2, a parcel 3, a blank row 4, the bad row 5 — so a row number counts the gap too.
        using var file = Workbook(Headers, RowOf(), Blank(), bad);
        var sheet = Sheet(file);
        Assert.Equal(Delivered, Assert.Single(sheet.Parcels));
        return sheet;
    }

    [Theory]
    [InlineData("-")]
    [InlineData("")]
    [InlineData("31/10/2026")]
    public void ARowWithoutAShipDay_IsNamed(string shippedOn)
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "100000000002", shippedOn: shippedOn));

        Assert.Equal(new DhlUnreadRow(5, "100000000002", DhlUnreadReason.NoShipDay, null), Assert.Single(sheet.Unread));
    }

    [Fact]
    public void ARowWithoutARecipient_IsNamed()
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "100000000002", name: "  "));

        Assert.Equal(
            new DhlUnreadRow(5, "100000000002", DhlUnreadReason.NoRecipient, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("12,5,5")]
    [InlineData("99999999999999999999999999999")]
    public void ADoorAmountThatIsNoAmount_IsNamed(string text)
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "100000000002", doorAmount: text));

        Assert.Equal(
            new DhlUnreadRow(5, "100000000002", DhlUnreadReason.BadAmount, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Theory]
    [InlineData(-5d)]
    [InlineData(1e300)]
    public void ADoorAmountInANumberCellThatIsNegativeOrPastMoney_IsNamed(double number)
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "100000000002", doorAmount: number));

        Assert.Equal(
            new DhlUnreadRow(5, "100000000002", DhlUnreadReason.BadAmount, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Theory]
    [InlineData("4250 5432")]
    [InlineData("10000000000X")]
    [InlineData("TOPLAM")]
    public void ATrackingNumberThatIsNotAllDigits_OnARowWithAShipDayAndRecipient_IsNamedAsWritten(string written)
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "  " + written + " "));

        Assert.Equal(
            new DhlUnreadRow(5, written, DhlUnreadReason.BadTrackingNumber, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Fact]
    public void ATrackingNumberThatIsNotAllDigits_OnARowWithOnlyAShipDay_OrOnlyARecipient_IsNamed()
    {
        using var file = Workbook(
            Headers,
            RowOf(),
            new Dictionary<string, object?> { ["GONDERI NO"] = "10000000000X", ["GONDERI TARIHI"] = Day(2026, 10, 31) },
            new Dictionary<string, object?> { ["GONDERI NO"] = "10000000000Y", ["ALICI ADI"] = "FATMA ÇELİK" }
        );

        var sheet = Sheet(file);

        Assert.Equal(
            [
                new DhlUnreadRow(4, "10000000000X", DhlUnreadReason.BadTrackingNumber, October31),
                new DhlUnreadRow(5, "10000000000Y", DhlUnreadReason.BadTrackingNumber, null),
            ],
            sheet.Unread
        );
    }

    [Fact]
    public void AGarbledDeliveredDay_IsNamed()
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "100000000002", deliveredOn: "yarın"));

        Assert.Equal(
            new DhlUnreadRow(5, "100000000002", DhlUnreadReason.BadDay, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Fact]
    public void AGarbledReturnStartedDay_IsNamed()
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "100000000002", returnStartedOn: "31/10/2026"));

        Assert.Equal(
            new DhlUnreadRow(5, "100000000002", DhlUnreadReason.BadDay, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Fact]
    public void AGarbledReturnedDay_IsNamed()
    {
        var sheet = ReadWithOneBadRow(RowOf(trackingNumber: "100000000002", returnedOn: "x"));

        Assert.Equal(
            new DhlUnreadRow(5, "100000000002", DhlUnreadReason.BadDay, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Fact]
    public void EveryBadRowIsNamed_InTheOrderOfTheFile()
    {
        using var file = Workbook(
            Headers,
            RowOf(),
            RowOf(trackingNumber: "100000000002", name: ""),
            OnItsWay("100000000003", "FATMA ÇELİK"),
            RowOf(trackingNumber: "100000000004", doorAmount: "abc")
        );

        var sheet = Sheet(file);

        Assert.Equal(["100000000001", "100000000003"], sheet.Parcels.Select(p => p.TrackingNumber));
        Assert.Equal(
            [
                new DhlUnreadRow(4, "100000000002", DhlUnreadReason.NoRecipient, October31),
                new DhlUnreadRow(6, "100000000004", DhlUnreadReason.BadAmount, October31),
            ],
            sheet.Unread
        );
    }

    // ─── Where the header sits, which sheet, which file ──────────────────────────

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(10)]
    public void TheHeaderRowIsFoundWithinTheFirstTenRows(int headerRow)
    {
        using var file = Workbook(Headers, [RowOf(), RowOf(trackingNumber: "100000000002", name: "")], headerRow);

        var sheet = Sheet(file);

        Assert.Equal(Delivered, Assert.Single(sheet.Parcels));
        Assert.Equal(
            new DhlUnreadRow(headerRow + 2, "100000000002", DhlUnreadReason.NoRecipient, October31),
            Assert.Single(sheet.Unread)
        );
    }

    [Fact]
    public void AHeaderRowBeyondTheTenthRow_IsRefused()
    {
        using var file = Workbook(Headers, [RowOf()], headerRow: 11);

        Assert.Equal(OrderTrackingErrors.DhlUnreadable, DhlExportFile.Read(file).Error);
    }

    [Fact]
    public void OnlyTheFirstSheetIsRead()
    {
        using var file = Workbook(
            Headers,
            [RowOf()],
            more: book =>
            {
                var second = book.AddWorksheet("Sheet2");
                for (var c = 0; c < Headers.Length; c++)
                {
                    second.Cell(2, c + 1).Value = Headers[c];
                }

                second.Cell(3, 1).Value = "31.10.2026";
                second.Cell(3, 2).Value = "100000000009";
                second.Cell(3, Array.IndexOf(Headers, "ALICI ADI") + 1).Value = "BAŞKA KİŞİ";
            }
        );

        Assert.Equal(Delivered, Parcels(file).Single());
    }

    [Fact]
    public void AWorkbookWithoutDhlHeaders_IsRefused()
    {
        using var file = Workbook(
            ["Ad", "Soyad"],
            new Dictionary<string, object?> { ["Ad"] = "Ayşe", ["Soyad"] = "Karaca" }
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
    public void AnEmptySheet_IsRefused()
    {
        using var book = new XLWorkbook();
        book.AddWorksheet("Sheet1");
        using var file = new MemoryStream();
        book.SaveAs(file);
        file.Position = 0;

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
    public void ARenamedCsv_IsRefused()
    {
        var csv = string.Join(";", Headers) + "\r\n31.10.2026;100000000001;AYŞE KARACA\r\n";
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(csv));

        Assert.Equal(OrderTrackingErrors.DhlUnreadable, DhlExportFile.Read(file).Error);
    }

    [Fact]
    public void AnEmptyStream_IsRefused()
    {
        using var file = new MemoryStream();

        Assert.Equal(OrderTrackingErrors.DhlUnreadable, DhlExportFile.Read(file).Error);
    }

    // ─── The days the report covers ──────────────────────────────────────────────

    [Fact]
    public void TheTitle_NamesTheDaysTheReportCovers()
    {
        using var file = Workbook(Headers, RowOf());

        Assert.Equal(DhlReportRange.Between(new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 2)), Sheet(file).Range);
    }

    [Theory]
    [InlineData("05.09.2026 ile 15.10.2026 Arası Gönderi Takip Raporu", 9, 5, 10, 15)]
    [InlineData("  26.10.2026 İLE 2.11.2026 arası gönderi takip raporu ", 10, 26, 11, 2)]
    public void TheTitle_IsReadInAnyCaseAndPadding(string title, int fromMonth, int fromDay, int toMonth, int toDay)
    {
        using var file = Workbook(Headers, [RowOf()], title: title);

        Assert.Equal(
            DhlReportRange.Between(new DateOnly(2026, fromMonth, fromDay), new DateOnly(2026, toMonth, toDay)),
            Sheet(file).Range
        );
    }

    /// <summary>
    /// Without DHL's title the file's own ship days stand in — every row's that says when it left, an unread one
    /// included: what the file covers is not what of it could be read.
    /// </summary>
    [Fact]
    public void WithoutATitle_TheRangeIsTheFilesShipDays()
    {
        using var file = Workbook(
            Headers,
            [
                RowOf(),
                OnItsWay("100000000002", "FATMA ÇELİK"),
                RowOf(trackingNumber: "100000000003", shippedOn: "20.10.2026", name: ""),
            ],
            title: null
        );

        Assert.Equal(DhlReportRange.Between(new DateOnly(2026, 10, 20), new DateOnly(2026, 11, 1)), Sheet(file).Range);
    }

    [Fact]
    public void ATitleThatNamesNoDays_IsPassedOver_ForTheShipDays()
    {
        using var file = Workbook(Headers, [RowOf()], title: "Gönderi Takip Raporu");

        Assert.Equal(DhlReportRange.Between(October31, October31), Sheet(file).Range);
    }

    [Fact]
    public void AReportWithoutATitleOrARow_CoversNoDays()
    {
        using var file = Workbook(Headers, [], title: null);

        Assert.Null(Sheet(file).Range);
    }

    [Fact]
    public void ARange_RunsFromTheEarlierDay_WhicheverWayItIsGiven()
    {
        var range = DhlReportRange.Between(new DateOnly(2026, 11, 2), new DateOnly(2026, 10, 1));

        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 2)), (range.From, range.To));
    }

    // ─── The old BIFF .xls, as DHL hands it over ────────────────────────────────

    [Fact]
    public void ABiffXls_ReadsTextDaysAmountsAndTurkishLetters()
    {
        // Made by Excel (BIFF8, "Excel 97-2003") from invented rows: text days and amounts as DHL's .xls keeps them,
        // a date cell, a number cell, a tracking number typed as a number, and the letters ÇĞİÖŞÜ.
        using var file = File.OpenRead(
            Path.Combine(AppContext.BaseDirectory, "OrderTracking", "Fixtures", "dhl-report-sample.xls")
        );

        var result = DhlExportFile.Read(file);

        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Empty(result.Value.Unread);
        Assert.Equal(
            [
                new DhlParcelData(
                    "100000000001",
                    new DateOnly(2026, 10, 31),
                    "RF100000001",
                    "ÇAĞLAR ŞAHİN",
                    "İZMİR",
                    1500m,
                    "Teslim Edildi",
                    "Teslim",
                    new DateOnly(2026, 11, 2),
                    null,
                    null,
                    "SUBE.NET"
                ),
                new DhlParcelData(
                    "100000000002",
                    new DateOnly(2026, 11, 1),
                    "IK-100001-0001-1",
                    "ÖZGÜR ÜNAL",
                    "ANKARA",
                    3000m,
                    "Dağıtımda",
                    "Yolda",
                    null,
                    null,
                    null,
                    "SUBE.NET-TRENDYOL_MP"
                ),
                new DhlParcelData(
                    "100000000003",
                    new DateOnly(2026, 10, 29),
                    "RF100000003",
                    "ŞÜKRÜ ÖĞÜT",
                    "BURSA",
                    19.75m,
                    "Gönderi iade sürecinde",
                    "İade",
                    null,
                    new DateOnly(2026, 11, 1),
                    null,
                    "SUBE.NET"
                ),
            ],
            result.Value.Parcels
        );
    }

    /// <summary>
    /// A BIFF .xls cut short — a download that stopped, a file half copied — is "DHL's file could not be read", never an
    /// exception: whether the cut falls inside the header, the directory or the sheet's own stream.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(512)]
    [InlineData(4096)]
    [InlineData(14000)]
    [InlineData(27000)]
    public void ACutShortBiffXls_IsUnreadable_NeverAnException(int keep)
    {
        var whole = File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "OrderTracking", "Fixtures", "dhl-report-sample.xls")
        );
        using var cut = new MemoryStream(whole, 0, keep);

        var result = DhlExportFile.Read(cut);

        Assert.True(result.IsFailure);
        Assert.Equal(OrderTrackingErrors.DhlUnreadable, result.Error);
    }
}
