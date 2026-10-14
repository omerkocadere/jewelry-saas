namespace KuyumSmart.Application.Compliance.Platform;

/// <summary>One list MASAK published, as the platform first saw it.</summary>
public sealed record FreezeListVersionDto(
    int Id,
    DateTimeOffset FetchedAt,
    string ContentHash,
    int EntryCount,
    int UnSecurityCouncilCount,
    int ForeignRequestCount,
    int DomesticCount,
    int WeaponsOfMassDestructionCount
);

/// <summary>How the platform's copy of the list stands, and the last twenty versions of it, newest first.</summary>
public sealed record FreezeListOverviewDto(
    DateTimeOffset? LastAttemptAt,
    DateTimeOffset? LastConfirmedAt,
    int ConsecutiveFailures,
    string? LastError,
    int? LastRescannedVersionId,
    IReadOnlyList<FreezeListVersionDto> Versions
);
