using System.Globalization;
using System.Text;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Infrastructure.Services.Label;

internal sealed class ZplLabelRenderer(IOptions<LabelOptions> labelOptions, ILocalizer localizer) : IZplLabelRenderer
{
    /// <summary>
    /// The dimension name printed beside <c>{MEASUREMENT}</c>, in the caller's language.
    /// </summary>
    /// <remarks>
    /// Resolved here rather than from the enum: the four words are UI prose, and prose has no place
    /// in Domain, which has no localization dependency and therefore could only ever hold one
    /// language. The app ships tr/en/de and the frontend already carries all three translations of
    /// exactly these words, so a German tenant's hang tag read "Çevre 3" purely because of where the
    /// string lived. Same arrangement the export columns use (<c>Export.*</c>).
    /// <para>
    /// <see cref="CategoryMeasurementType.None"/> has no key and never needs one: a product in a
    /// measurement-less category never gets a <c>MeasurementValue</c>, so the caller's gate short-
    /// circuits first.
    /// </para>
    /// </remarks>
    private string MeasurementName(CategoryMeasurementType type) => localizer[$"Label.Measurement.{type}"];

    /// <inheritdoc />
    /// <remarks>
    /// The template is split into two parts by <see cref="Split"/>:
    /// <list type="bullet">
    ///   <item><b>Header</b> — the first <c>^XA…^XZ</c> block: printer configuration
    ///   (speed, darkness, media type, RFID mode). Emitted <b>once</b> per batch.</item>
    ///   <item><b>Body</b> — every subsequent <c>^XA…^XZ</c> block: the label layout
    ///   with field placeholders. Repeated <b>once per product</b>.</item>
    /// </list>
    /// </remarks>
    public string Render(Product[] products, string? tenantTemplate, int printCount)
    {
        var template = string.IsNullOrWhiteSpace(tenantTemplate) ? DefaultZplTemplate.Full : tenantTemplate;
        var (header, body) = Split(template);

        var publicBaseUrl = labelOptions.Value.PublicBaseUrl.TrimEnd('/');
        var output = new StringBuilder(header.Length + (body.Length * products.Length));
        output.Append(header);

        foreach (var product in products)
        {
            var vars = BuildVariables(product, publicBaseUrl, printCount);
            output.Append(ZplTemplateRenderer.Render(body, vars));
        }

        return output.ToString();
    }

    private Dictionary<string, string> BuildVariables(Product product, string publicBaseUrl, int printCount)
    {
        var isGramBased = product.PricingMode == PricingMode.GramBased;
        var karat = isGramBased ? (product.Purity?.ToLabelString() ?? string.Empty) : string.Empty;
        var weight =
            isGramBased && product.GrossWeight is { } gw
                ? (gw.ToString(LabelNumberFormats.Weight, LabelNumberFormats.Culture) + " gr")
                : string.Empty;
        var brand = (product.Tenant?.Name ?? string.Empty).ToUpperInvariant();

        // Null exactly when the product's category defines no measurement, so this is the whole gate —
        // the category never has to be loaded to render a label. Same culture as WEIGHT above and as
        // the PDF: both labels can end up in the same customer's hand, so both read `4,56`.
        var measurement =
            product.MeasurementValue?.ToString(LabelNumberFormats.Measurement, LabelNumberFormats.Culture)
            ?? string.Empty;

        // "Çevre 3", "Çap 15", … — the bare MEASUREMENT value doesn't say which dimension it is.
        // Needs Category loaded; the extended property pattern below treats a null Category (or an
        // unloaded one) as "doesn't match" rather than throwing, so this stays empty rather than error.
        var measurementLabel =
            product is { MeasurementValue: { } mv, Category.MeasurementType: var measurementType }
            && measurementType != CategoryMeasurementType.None
                ? $"{MeasurementName(measurementType)} {mv.ToString(LabelNumberFormats.Measurement, LabelNumberFormats.Culture)}"
                : string.Empty;

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // EncodeUtf8HexForZpl converts any non-ASCII characters to \XX hex byte sequences
            // that ZPL's ^FH\ indicator can decode under ^CI28 (UTF-8). This ensures Turkish
            // characters (Ğ, Ş, İ, etc.) survive Zebra Browser Print's /write API, which does
            // not reliably forward raw multi-byte Unicode through its internal encoding layer.
            ["PRODUCT_CODE"] = EncodeUtf8HexForZpl(product.Code.ToUpperInvariant()),
            ["KARAT"] = karat, // ToLabelString() always returns ASCII-only strings (e.g. "14K", "925")
            ["WEIGHT"] = weight, // Numeric + "gr" — always ASCII
            ["MEASUREMENT"] = measurement, // Digits and at most one "," — always ASCII
            ["MEASUREMENT_LABEL"] = EncodeUtf8HexForZpl(measurementLabel), // e.g. "Çevre 3" — has diacritics
            ["BRAND"] = EncodeUtf8HexForZpl(brand),
            // QR_DATA is a URL — must NOT be uppercased (case-sensitive path). URLs are ASCII-safe.
            ["QR_DATA"] = $"{publicBaseUrl}/p/{product.ShortCode}",
            ["EPC"] = EpcGenerator.Generate(product.TenantId, product.Id),
            // Invariant, unlike WEIGHT/MEASUREMENT above: this one lands in `^PQ{PRINT_COUNT},0,0,Y`,
            // a command parameter, where a comma would break the command rather than the typography.
            ["PRINT_COUNT"] = printCount.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// Encodes a string for use in a ZPL field guarded by <c>^FH\</c> (backslash hex indicator)
    /// and <c>^CI28</c> (UTF-8). Each non-ASCII byte in the UTF-8 representation is written as
    /// <c>\XX</c> so the full payload remains ASCII-safe in transit through Zebra Browser Print.
    /// The printer reconstructs the original characters via its UTF-8 decoder.
    /// </summary>
    /// <remarks>
    /// Without this encoding, raw multi-byte Unicode characters (e.g. Ğ = 0xC4 0x9E in UTF-8)
    /// are embedded literally in the ZPL string. Zebra Browser Print's <c>/write</c> endpoint
    /// processes the JSON payload using its own internal encoding, which may strip or corrupt
    /// bytes outside the ASCII range — causing characters like Ğ, Ş, or İ to disappear entirely
    /// (printing "TOPALO LU" instead of "TOPALOĞLU").
    /// </remarks>
    private static string EncodeUtf8HexForZpl(string value)
    {
        // Fast path — all ASCII and no backslash: return as-is.
        // Backslash must be excluded from the fast path: with ^FH\ active the printer
        // treats any \XX sequence as a hex byte, so a literal \ must be encoded as \5C.
        if (value.Length == 0 || (Ascii.IsValid(value) && !value.Contains('\\')))
            return value;

        var utf8Bytes = Encoding.UTF8.GetBytes(value);
        var sb = new StringBuilder(utf8Bytes.Length * 3); // Worst case: \XX per byte
        foreach (var b in utf8Bytes)
        {
            // Encode non-ASCII bytes AND the backslash (0x5C) as \XX hex sequences.
            // Non-ASCII: multi-byte UTF-8 characters (e.g. Ğ = \C4\9E) that Zebra
            //   Browser Print's /write API may corrupt when forwarded to the printer.
            // Backslash: would otherwise be misread as a ^FH\ hex introducer, silently
            //   corrupting the printed value (e.g. CODE\AB → byte 0xAB instead of "\AB").
            if (b is < 128 and not (byte)'\\')
                sb.Append((char)b);
            else
                sb.Append('\\').Append(b.ToString("X2"));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Splits a two-block ZPL template into a <b>header</b> and a <b>body</b>:
    /// <list type="bullet">
    ///   <item><b>Header</b> — the first <c>^XA…^XZ</c> block. Contains printer
    ///   configuration commands (~TA, ~JS, ^PR, ^RS, etc.). Sent to the printer
    ///   <b>once</b> at the start of a batch to set global parameters.</item>
    ///   <item><b>Body</b> — the second (and any following) <c>^XA…^XZ</c> block(s).
    ///   Contains the actual label layout with field placeholders ({BRAND}, {QR_DATA},
    ///   {EPC}, etc.). Rendered and sent <b>once per product</b>.</item>
    /// </list>
    /// Templates with only one <c>^XA</c> block are treated as body-only (the
    /// config block is omitted and the single block repeats per product).
    /// </summary>
    private static (string Header, string Body) Split(string template)
    {
        const string end = "^XZ";
        var firstEnd = template.IndexOf(end, StringComparison.Ordinal);
        if (firstEnd < 0)
            return (string.Empty, template);

        var secondStart = template.IndexOf("^XA", firstEnd + end.Length, StringComparison.Ordinal);
        if (secondStart < 0)
            return (string.Empty, template); // single-block template — repeat whole thing.

        var headerEnd = firstEnd + end.Length;
        // Consume any trailing CRLF or LF so the split is clean on both Windows and Unix.
        if (headerEnd < template.Length && template[headerEnd] == '\r')
            headerEnd++;
        if (headerEnd < template.Length && template[headerEnd] == '\n')
            headerEnd++;

        return (template[..headerEnd], template[secondStart..]);
    }
}
