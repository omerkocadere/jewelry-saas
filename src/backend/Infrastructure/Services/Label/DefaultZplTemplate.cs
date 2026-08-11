namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Embedded default ZPL template used when a tenant has no custom
/// <c>LabelZplTemplate</c> configured. Targets the Zebra ZD621R RFID printer.
/// </summary>
internal static class DefaultZplTemplate
{
    /// <summary>
    /// Printer configuration block — emitted <b>once</b> at the top of a batch.
    /// This block sets global printer parameters (speed, darkness, media type, RFID encoding).
    /// It is NOT repeated per product — only the <see cref="LabelBlock"/> repeats.
    /// </summary>
    public const string ConfigBlock =
        "^XA\n"
        + "~TA000\n"
        + "~JSN\n"
        + "^LT0\n"
        + "^MNW\n"
        + "^MTT\n"
        + "^PON\n"
        + "^PMN\n"
        + "^LH0,0\n"
        + "^JMA\n"
        + "^PR1,1\n"
        + "~SD19\n"
        + "^JUS\n"
        + "^LRN\n"
        + "^CI27\n"
        + "^PA0,1,1,0\n"
        + "^RS8,,,1\n"
        + "^XZ\n";

    /// <summary>
    /// Per-product label block, repeated for every product in the batch.
    /// Targets the Zebra ZD621R RFID printer (203 dpi, 75 mm × 36 mm label).
    /// Supported placeholders: {PRODUCT_CODE}, {MEASUREMENT}, {MEASUREMENT_LABEL}, {KARAT}, {WEIGHT},
    /// {BRAND}, {QR_DATA}, {EPC}, {PRINT_COUNT}.
    /// <list type="bullet">
    ///   <item><c>{BRAND}</c> — tenant name (printed both horizontally and vertically on the label).</item>
    ///   <item><c>{MEASUREMENT_LABEL}</c> — the dimension name and value together, e.g. "Çevre 3",
    ///     "Çap 15", or empty when the category defines none. On its own bottom row rather than
    ///     sharing the code line: it needs to name the dimension, not just the number, so it no longer
    ///     fits beside a variable-length code.</item>
    ///   <item><c>{MEASUREMENT}</c> — the bare value with no dimension name, e.g. "3". Unused by this
    ///     template (superseded by {MEASUREMENT_LABEL}) but still resolved, so a tenant template that
    ///     already adopted it keeps working.</item>
    ///   <item><c>{QR_DATA}</c> — full public product URL (e.g. <c>https://kuyumsmart.com/p/abc12</c>).</item>
    ///   <item><c>{EPC}</c> — 24-char hex EPC written to the RFID inlay via <c>^RFW</c>.</item>
    /// </list>
    /// <para>A tenant's own <c>LabelZplTemplate</c> is unaffected until it adds <c>{MEASUREMENT_LABEL}</c>
    /// (or <c>{MEASUREMENT}</c>) itself — the renderer resolves unknown placeholders to the empty
    /// string, never an error.</para>
    /// </summary>
    public const string LabelBlock =
        "^XA\n"
        + "^MMT\n"
        + "^PW599\n"
        + "^LL288\n"
        + "^LS0\n"
        + "\n"
        + "^FT56,160^BQN,2,4\n"
        + "^FH\\^FDLA,{QR_DATA}^FS\n"
        + "\n"
        + "^FT37,196^A0N,20,20\n"
        + "^FH\\^CI28^FD{BRAND}^FS^CI27\n"
        + "\n"
        + "^FT37,218^A0N,17,18\n"
        + "^FH\\^CI28^FD{PRODUCT_CODE}^FS^CI27\n"
        + "\n"
        + "^FT37,238^A0N,17,18\n"
        + "^FH\\^CI28^FD{KARAT}^FS^CI27\n"
        + "\n"
        + "^FT79,238^A0N,17,18\n"
        + "^FH\\^CI28^FD{WEIGHT}^FS^CI27\n"
        + "\n"
        + "^FT160,246^BXN,3,200,0,0,1,_,1\n"
        + "^FH\\^FD{QR_DATA}^FS\n"
        + "\n"
        + "^FT37,258^A0N,17,18\n"
        + "^FH\\^CI28^FD{MEASUREMENT_LABEL}^FS^CI27\n"
        + "\n"
        + "^RFW,H,1,2,1^FD3000^FS\n"
        + "^RFW,H,2,12,1^FD{EPC}^FS\n"
        + "\n"
        + "^PQ{PRINT_COUNT},0,0,Y\n"
        + "^XZ\n";

    /// <summary>
    /// Full default template (config + label) — the value used when a tenant
    /// has no <c>LabelZplTemplate</c>. The config block runs once, then the
    /// label block is repeated by the renderer for each product.
    /// </summary>
    public const string Full = ConfigBlock + LabelBlock;
}
