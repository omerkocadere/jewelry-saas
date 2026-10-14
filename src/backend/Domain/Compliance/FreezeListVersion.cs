namespace KuyumSmart.Domain.Compliance;

/// <summary>A list MASAK published, as this platform first saw it — written once each time the list changes.</summary>
/// <remarks>Every screening names the version it read, so an audit can be shown which list a sale was checked
/// against on its day.</remarks>
public class FreezeListVersion : BaseEntity<int>
{
    public DateTimeOffset FetchedAt { get; set; }

    /// <summary>SHA-256 of the list's content, lower-case hex — how "did it change" is answered.</summary>
    public string ContentHash { get; set; } = string.Empty;

    public int EntryCount { get; set; }

    public int UnSecurityCouncilCount { get; set; }

    public int ForeignRequestCount { get; set; }

    public int DomesticCount { get; set; }

    public int WeaponsOfMassDestructionCount { get; set; }

    public static FreezeListVersion Of(
        IReadOnlyCollection<FreezeListEntry> entries,
        string contentHash,
        DateTimeOffset at
    ) =>
        new()
        {
            FetchedAt = at,
            ContentHash = contentHash,
            EntryCount = entries.Count,
            UnSecurityCouncilCount = entries.Count(e => e.Section == FreezeListSection.UnSecurityCouncil),
            ForeignRequestCount = entries.Count(e => e.Section == FreezeListSection.ForeignRequest),
            DomesticCount = entries.Count(e => e.Section == FreezeListSection.Domestic),
            WeaponsOfMassDestructionCount = entries.Count(e => e.Section == FreezeListSection.WeaponsOfMassDestruction),
        };
}
