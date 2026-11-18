namespace KuyumSmart.Domain.Sales;

/// <summary>
/// The per-tenant, per-year fiş sequence.
/// </summary>
/// <remarks>
/// Its own table rather than <c>MAX(DocumentNo) + 1</c>: two sellers completing a document at the
/// same second would both read the same maximum and both be handed the same number. The counter is
/// bumped through a single <c>MERGE … WITH (HOLDLOCK)</c>, the same way <c>ProductCodeCounter</c> is.
/// </remarks>
public class SaleDocumentCounter : ITenantEntity
{
    public int TenantId { get; set; }

    public int Year { get; set; }

    public int LastSequence { get; set; }
}
