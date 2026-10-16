namespace KuyumSmart.Domain.OrderTracking;

/// <summary>
/// Which column of an order line a web-shop variant type fills — "Zincir Uzunluğu" is the size, "Figür Çeşitleri" the
/// figure. One row per variant type serves every product that has it, and a new product with a known type needs nothing.
/// </summary>
public sealed class VariantFieldMapping : BaseAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 200;

    public int TenantId { get; set; }

    /// <summary>The web shop's variant type name, exactly as it sends it.</summary>
    public string VariantTypeName { get; private set; } = string.Empty;

    public LineField Field { get; private set; }

    private VariantFieldMapping() { }

    public static VariantFieldMapping Create(string variantTypeName, LineField field) =>
        new() { VariantTypeName = variantTypeName.Trim(), Field = field };

    public void MapTo(LineField field) => Field = field;
}
