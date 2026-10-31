namespace KuyumSmart.Domain.Counterparties;

/// <summary>A label a tenant puts on its own cards — VIP, düzenli, kampanya.</summary>
/// <remarks>
/// Tenant-defined rather than a fixed enum: what is worth marking differs from tenant to tenant, and a
/// tenant that cannot add its own word will use the notes field instead, where nothing can filter on it.
/// </remarks>
public class CounterpartyTag : FullAuditableEntity<int>, ITenantEntity
{
    public const int NameMaxLength = 50;

    public int TenantId { get; set; }

    /// <summary>Unique within the tenant's live tags, as a user reads it (<see cref="NameKey"/>).</summary>
    public string Name
    {
        get;
        set
        {
            field = value;
            NameKey = NameKeyOf(value);
        }
    } = string.Empty;

    /// <summary>
    /// <see cref="Name"/> as a user reads it, case and marks aside (<see cref="NameKeyOf"/>): "VIP" and "vip" are one
    /// tag, "ışık" and "ISIK" too. What the tenant's tags are unique by; kept with every change of the name.
    /// </summary>
    public string NameKey { get; private set; } = string.Empty;

    /// <summary>Design-system token name for the chip, so tags read at a glance in a list.</summary>
    public string? Color { get; set; }

    public virtual ICollection<CounterpartyTagLink> Links { get; set; } = [];

    /// <summary>
    /// A name as <see cref="NameKey"/> holds it: <see cref="TextFolding.FoldDiacritics"/>, clipped to the name's length.
    /// </summary>
    public static string NameKeyOf(string name)
    {
        var folded = name.FoldDiacritics();
        return folded.Length > NameMaxLength ? folded[..NameMaxLength] : folded;
    }
}
