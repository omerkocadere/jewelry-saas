namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>What a refresh found.</summary>
/// <param name="VersionId">The list now held — null only before the platform has ever held one.</param>
/// <param name="Changed">MASAK answered with a different list, now stored.</param>
/// <param name="Stale">MASAK could not be had, or answered with something refused; the held list is older than asked.</param>
/// <param name="LastConfirmedAt">When MASAK last answered with a list we accepted.</param>
public sealed record FreezeListFreshness(int? VersionId, bool Changed, bool Stale, DateTimeOffset? LastConfirmedAt);
