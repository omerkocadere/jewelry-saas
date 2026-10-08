namespace KuyumSmart.Domain.Counterparties;

/// <summary>One recorded conversation with a customer.</summary>
/// <remarks>
/// The thing a jeweler otherwise keeps in their head — "geldi, 22 ayar bilezik baktı, fiyat
/// bekliyor" — and loses when the person who spoke to them is off that day. Who wrote it and when
/// come from the audit stamps; the seller's name is resolved for display the same way transfer
/// requests do it.
/// </remarks>
public class CounterpartyNote : FullAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    public CounterpartyNoteKind Kind { get; set; }

    public string Body { get; set; } = string.Empty;

    public virtual Counterparty? Counterparty { get; set; }
}
