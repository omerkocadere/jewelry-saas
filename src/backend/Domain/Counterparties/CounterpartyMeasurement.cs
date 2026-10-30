using KuyumSmart.Domain.Products;

namespace KuyumSmart.Domain.Counterparties;

/// <summary>A measurement kept on a customer card — ring size, bracelet length.</summary>
/// <remarks>
/// <para>Directly useful at the counter: a customer who bought a size 16 ring last year does not have
/// to be measured again, and a tenant that knows it can call when something in that size arrives.</para>
///
/// <para>Reuses <see cref="CategoryMeasurementType"/> rather than inventing a second vocabulary for
/// the same four things — a product's size and the wearer's size have to mean the same thing or the
/// pairing is useless.</para>
/// </remarks>
public class CounterpartyMeasurement : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    public CategoryMeasurementType MeasurementType { get; set; }

    /// <summary>Same precision as <c>Product.MeasurementValue</c> — decimal(5,2).</summary>
    public decimal Value { get; set; }

    public string? Note { get; set; }

    public virtual Counterparty? Counterparty { get; set; }
}
