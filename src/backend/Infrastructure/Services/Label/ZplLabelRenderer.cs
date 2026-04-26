using System.Globalization;
using System.Text;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.Label;

internal sealed class ZplLabelRenderer(IOptions<LabelOptions> labelOptions) : IZplLabelRenderer
{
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

    private static Dictionary<string, string> BuildVariables(Product product, string publicBaseUrl, int printCount)
    {
        var isGramBased = product.PricingMode == PricingMode.GramBased;
        var karat = isGramBased ? product.Purity.ToLabelString() : string.Empty;
        var weight =
            isGramBased && product.GrossWeight is { } gw
                ? (gw.ToString("0.00", CultureInfo.InvariantCulture) + " GR")
                : string.Empty;
        var brand = (product.Tenant?.Name ?? string.Empty).ToUpperInvariant();

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PRODUCT_CODE"] = product.Code.ToUpperInvariant(),
            ["KARAT"] = karat, // ToLabelString() already returns uppercase (e.g. "14K", "925")
            ["WEIGHT"] = weight,
            ["BRAND"] = brand,
            // QR_DATA is a URL — must NOT be uppercased (case-sensitive path).
            ["QR_DATA"] = $"{publicBaseUrl}/p/{product.ShortCode}",
            ["EPC"] = EpcGenerator.Generate(product.TenantId, product.StoreId, product.Id),
            ["PRINT_COUNT"] = printCount.ToString(CultureInfo.InvariantCulture),
        };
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
