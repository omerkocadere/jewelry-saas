namespace KuyumSmart.Domain.Compliance;

/// <summary>How the platform's copy of the list stands: when MASAK was last asked, last answered, and what went wrong.</summary>
/// <remarks>One row, <see cref="SingletonId"/>, seeded by the migration.</remarks>
public class FreezeListStatus : BaseEntity<int>
{
    public const int SingletonId = 1;

    /// <summary>When MASAK was last asked, answered or not.</summary>
    public DateTimeOffset? LastAttemptAt { get; set; }

    /// <summary>When MASAK last answered with a list we accepted — the list is known to be current as of then.</summary>
    public DateTimeOffset? LastConfirmedAt { get; set; }

    /// <summary>Failed asks since the last accepted answer.</summary>
    public int ConsecutiveFailures { get; set; }

    /// <summary>Why the last ask failed, in English, for the platform screen. Never a name or a number from the list.</summary>
    public string? LastError { get; set; }

    /// <summary>The version whose open-relationship rescan has run — see <c>OpenRelationshipRescan</c>.</summary>
    public int? LastRescannedVersionId { get; set; }

    /// <summary>MASAK answered with a list we accepted, changed or not.</summary>
    public void Confirm(DateTimeOffset at)
    {
        LastAttemptAt = at;
        LastConfirmedAt = at;
        ConsecutiveFailures = 0;
        LastError = null;
    }

    /// <summary>MASAK could not be had, or answered with something refused.</summary>
    public void Fail(DateTimeOffset at, string error)
    {
        LastAttemptAt = at;
        ConsecutiveFailures++;
        LastError = error;
    }
}
