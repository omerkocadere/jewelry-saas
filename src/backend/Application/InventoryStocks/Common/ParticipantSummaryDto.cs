using KuyumSmart.Application.Common.UserNames;

namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// Per-participant summary for an inventory scan session.
/// </summary>
/// <remarks>
/// <see cref="User"/> arrives at its default from SQL and is filled in memory by
/// <c>ParticipantEnrichment.WithNames</c>. It used to be projected through a Mapster config that
/// joined the user rows, which carry the soft-delete query filter — so every participant tag went
/// blank the moment that person left.
/// </remarks>
public record ParticipantSummaryDto
{
    public int UserId { get; init; }
    public UserDisplay User { get; init; } = new(string.Empty, false);
    public int ScansCount { get; init; }
    public DateTimeOffset? LastScanAt { get; init; }
}
