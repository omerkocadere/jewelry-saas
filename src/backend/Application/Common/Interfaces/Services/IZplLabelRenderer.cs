using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Common.Interfaces.Services;

/// <summary>
/// Renders a ZPL batch (configuration block + one label block per product)
/// that can be streamed straight to a Zebra printer via Browser Print.
/// </summary>
public interface IZplLabelRenderer
{
    /// <summary>
    /// Renders a tenant-scoped ZPL batch. When <paramref name="tenantTemplate"/>
    /// is null or whitespace the embedded default template is used.
    /// </summary>
    /// <param name="products">Products to label, ordered as they will print. Each product must have its <c>ShortCode</c> and <c>Tenant</c> navigation property loaded.</param>
    /// <param name="tenantTemplate">Tenant-specific full ZPL template, or null for default.</param>
    /// <param name="printCount">How many physical labels to print per product (<c>^PQ</c>).</param>
    string Render(Product[] products, string? tenantTemplate, int printCount);
}
