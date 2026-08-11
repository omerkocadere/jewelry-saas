using Microsoft.Extensions.Options;
using KuyumSmart.Application.Common.Interfaces.Localization;
using KuyumSmart.Domain.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Stores;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Infrastructure.Services.Label;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// The ZPL string is the entire contract with the printer — there is no schema, no round-trip and
/// no error if a field comes out malformed; the label just prints wrong. These lock the parts that
/// are easy to break silently: the decimal separator, the placeholder substitution, and the hex
/// encoding that carries Turkish characters through Zebra Browser Print.
/// </summary>
public class ZplLabelRendererTests
{
    /// <summary>
    /// Serves one language's dimension names. These tests are about hex encoding and placeholder
    /// substitution rather than translation content — but they need a word with diacritics in it to
    /// have anything to encode, so the stub carries real values instead of echoing keys the way
    /// <c>FakeLocalizer</c> does.
    /// </summary>
    private sealed class MeasurementLocalizer(Dictionary<string, string> names) : ILocalizer
    {
        /// <summary>Matches <c>AppTranslations.tr.json</c>.</summary>
        public static MeasurementLocalizer Turkish { get; } =
            new(
                new(StringComparer.Ordinal)
                {
                    ["Label.Measurement.Size"] = "Ölçü",
                    ["Label.Measurement.Length"] = "Uzunluk",
                    ["Label.Measurement.Width"] = "Çevre",
                    ["Label.Measurement.Diameter"] = "Çap",
                }
            );

        /// <summary>Matches <c>AppTranslations.de.json</c>.</summary>
        public static MeasurementLocalizer German { get; } =
            new(new(StringComparer.Ordinal) { ["Label.Measurement.Diameter"] = "Durchmesser" });

        public string this[Error error] => error.DeveloperMessage;
        public string this[string key, string fallback] => names.GetValueOrDefault(key, fallback);
        public string this[string key] => names.GetValueOrDefault(key, key);

        public string Format(string key, params ReadOnlySpan<object?> args) => this[key];
    }

    private static ZplLabelRenderer Renderer(ILocalizer? localizer = null) =>
        new(
            Options.Create(new LabelOptions { PublicBaseUrl = "https://kuyumsmart.example/" }),
            localizer ?? MeasurementLocalizer.Turkish
        );

    private static Product GramBasedProduct(decimal? measurement = null, decimal? grossWeight = 12.5m) =>
        new()
        {
            Id = 42,
            TenantId = 7,
            Code = "YZK-00001",
            ShortCode = "abc12",
            PricingMode = PricingMode.GramBased,
            Purity = Karat.Karat14,
            GrossWeight = grossWeight,
            MeasurementValue = measurement,
            // ASCII-only dimension name (unlike Size "Ölçü" or Width "Çevre") so most assertions
            // below don't also have to reason about hex-encoded diacritics.
            Category = new Category { MeasurementType = CategoryMeasurementType.Length },
            Tenant = new Tenant { Name = "Goldman" },
            Store = new Store { Name = "Kuyumcukent" },
        };

    private static string Render(Product product) => Renderer().Render([product], tenantTemplate: null, printCount: 1);

    /// <summary>
    /// Runs <paramref name="assert"/> with the ambient culture forced to one whose decimal separator
    /// is a dot. The label must still print a comma — that is what proves the renderer pins
    /// <see cref="LabelNumberFormats.Culture"/> rather than inheriting whatever the server thread
    /// happens to carry.
    /// </summary>
    private static void UnderDotAmbientCulture(Action assert)
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("en-US");
        try
        {
            assert();
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// The tag and the PDF print the same product and a customer can hold both, so both read
    /// <c>4,56</c>. The ZPL path used to force a dot here; nothing technical required it, because
    /// inside a <c>^FD…^FS</c> block the text is literal data.
    /// </summary>
    [Fact]
    public void MeasurementUsesACommaRegardlessOfTheAmbientCulture() =>
        UnderDotAmbientCulture(() =>
        {
            var zpl = Render(GramBasedProduct(measurement: 17.5m));

            Assert.Contains("17,5", zpl, StringComparison.Ordinal);
            Assert.DoesNotContain("17.5", zpl, StringComparison.Ordinal);
        });

    [Fact]
    public void WeightUsesACommaRegardlessOfTheAmbientCulture() =>
        UnderDotAmbientCulture(() =>
        {
            var zpl = Render(GramBasedProduct(grossWeight: 4.56m));

            Assert.Contains("4,56 gr", zpl, StringComparison.Ordinal);
            Assert.DoesNotContain("4.56", zpl, StringComparison.Ordinal);
        });

    /// <summary>
    /// The one field that must stay invariant: it lands in <c>^PQ{PRINT_COUNT},0,0,Y</c>, a command
    /// parameter, where a comma would be read as the next argument.
    /// </summary>
    [Fact]
    public void PrintCountStaysInvariantBecauseItIsACommandParameter() =>
        UnderDotAmbientCulture(() =>
        {
            var zpl = Renderer().Render([GramBasedProduct()], tenantTemplate: null, printCount: 3);

            Assert.Contains("^PQ3,0,0,Y", zpl, StringComparison.Ordinal);
        });

    /// <summary>
    /// <c>decimal(5,2)</c> stores a ring size as <c>17.00</c>; the tag has no room for the padding.
    /// </summary>
    [Fact]
    public void MeasurementDropsTrailingZeroes()
    {
        var zpl = Render(GramBasedProduct(measurement: 17.00m));

        Assert.Contains("Uzunluk 17", zpl, StringComparison.Ordinal);
        Assert.DoesNotContain("17.00", zpl, StringComparison.Ordinal);
    }

    /// <summary>
    /// The dimension name is Turkish and can carry diacritics — same hex-encoding rule as
    /// <see cref="NonAsciiBrandIsHexEncoded"/> applies to <c>{MEASUREMENT_LABEL}</c> too.
    /// </summary>
    [Fact]
    public void MeasurementLabelNamesTheDimensionAndHexEncodesDiacritics()
    {
        var product = GramBasedProduct(measurement: 15m);
        product.Category = new Category { MeasurementType = CategoryMeasurementType.Diameter };

        var zpl = Render(product);

        Assert.DoesNotContain("Çap", zpl, StringComparison.Ordinal);
        Assert.Contains("\\C3\\87ap 15", zpl, StringComparison.Ordinal); // "Ç", UTF-8 C3 87
    }

    /// <summary>
    /// The dimension name follows the caller's language, which is the whole reason it moved out of a
    /// Domain enum extension: held there it could only ever be Turkish, so a German tenant's hang tag
    /// printed "Çap 15".
    /// </summary>
    [Fact]
    public void MeasurementNameFollowsTheCallersLanguage()
    {
        var product = GramBasedProduct(measurement: 15m);
        product.Category = new Category { MeasurementType = CategoryMeasurementType.Diameter };

        var zpl = Renderer(MeasurementLocalizer.German).Render([product], tenantTemplate: null, printCount: 1);

        Assert.Contains("Durchmesser 15", zpl, StringComparison.Ordinal);
        Assert.DoesNotContain("\\C3\\87ap", zpl, StringComparison.Ordinal);
    }

    /// <summary>
    /// Null exactly when the category defines no measurement — both placeholders must leave no
    /// trace, not the literal placeholder text.
    /// </summary>
    [Fact]
    public void AbsentMeasurementLeavesNoPlaceholderBehind()
    {
        var zpl = Render(GramBasedProduct(measurement: null));

        Assert.DoesNotContain("{MEASUREMENT}", zpl, StringComparison.Ordinal);
        Assert.DoesNotContain("{MEASUREMENT_LABEL}", zpl, StringComparison.Ordinal);
        Assert.DoesNotContain("Uzunluk", zpl, StringComparison.Ordinal);
        Assert.Contains("YZK-00001", zpl, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryPlaceholderIsSubstituted()
    {
        var zpl = Render(GramBasedProduct(measurement: 17.5m));

        Assert.DoesNotContain("{", zpl, StringComparison.Ordinal);
    }

    /// <summary>
    /// Turkish characters must leave as <c>\XX</c> hex bytes: Zebra Browser Print's /write API does
    /// not reliably forward raw multi-byte Unicode.
    /// </summary>
    [Fact]
    public void NonAsciiBrandIsHexEncoded()
    {
        var product = GramBasedProduct();
        product.Tenant = new Tenant { Name = "Şahin" };

        var zpl = Render(product);

        Assert.DoesNotContain("Ş", zpl, StringComparison.Ordinal);
        Assert.Contains("\\C5\\9E", zpl, StringComparison.Ordinal); // Ş uppercased, UTF-8 C5 9E
    }

    /// <summary>
    /// A URL is case-sensitive, so the code may be uppercased on the label but the QR payload
    /// must not be.
    /// </summary>
    [Fact]
    public void QrPayloadKeepsTheShortCodeCase()
    {
        var zpl = Render(GramBasedProduct());

        Assert.Contains("https://kuyumsmart.example/p/abc12", zpl, StringComparison.Ordinal);
    }

    /// <summary>
    /// The printer configuration block is emitted once for the batch, not once per product — a
    /// second copy re-runs calibration mid-run.
    /// </summary>
    [Fact]
    public void ConfigBlockIsEmittedOncePerBatch()
    {
        var zpl = Renderer().Render([GramBasedProduct(), GramBasedProduct()], tenantTemplate: null, printCount: 1);

        var configOccurrences = zpl.Split("~JSN").Length - 1;
        Assert.Equal(1, configOccurrences);
        // …while the per-product body repeats.
        Assert.Equal(2, zpl.Split("^RFW,H,2,12,1").Length - 1);
    }

    /// <summary>
    /// A tenant template that never adopted <c>{MEASUREMENT}</c> keeps working — unknown and unused
    /// placeholders both resolve quietly rather than throwing.
    /// </summary>
    [Fact]
    public void TenantTemplateWithoutMeasurementStillRenders()
    {
        var custom = "^XA^XZ\n^XA^FD{PRODUCT_CODE}^FS^FD{UNKNOWN_FIELD}^FS^XZ\n";

        var zpl = Renderer().Render([GramBasedProduct(measurement: 17.5m)], custom, printCount: 1);

        Assert.Contains("YZK-00001", zpl, StringComparison.Ordinal);
        Assert.DoesNotContain("{UNKNOWN_FIELD}", zpl, StringComparison.Ordinal);
    }

    /// <summary>
    /// Non-gram pricing has no karat or weight to print; the fields must come out empty rather than
    /// carrying a stale zero.
    /// </summary>
    [Fact]
    public void FixedPriceProductPrintsNoKaratOrWeight()
    {
        var product = GramBasedProduct();
        product.PricingMode = PricingMode.FixedCost;

        var zpl = Render(product);

        Assert.DoesNotContain("gr", zpl, StringComparison.Ordinal);
        Assert.DoesNotContain("14K", zpl, StringComparison.Ordinal);
    }
}
