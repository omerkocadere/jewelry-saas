namespace KuyumSmart.Domain.Compliance;

/// <summary>That a card was screened, against which list, why, and with what outcome — the record an audit reads.</summary>
/// <remarks>Written for every screening, clear or not. Carries no name and no number: the card and the version say them.</remarks>
public class FreezeListScreening : BaseEntity<long>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    /// <summary>The list read. Null only when the platform has never held a list at all.</summary>
    public int? VersionId { get; set; }

    public DateTimeOffset ScreenedAt { get; set; }

    public ScreeningTrigger Trigger { get; set; }

    /// <summary>Whether the screening stopped the transaction.</summary>
    public bool Held { get; set; }

    /// <summary>MASAK could not be reached, so the last list held was read instead.</summary>
    public bool ListWasStale { get; set; }
}
