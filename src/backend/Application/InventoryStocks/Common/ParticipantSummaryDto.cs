namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// Per-participant summary for a QR-scan inventory session.
/// Populated by handlers via a join with the Identity user store.
/// </summary>
public record ParticipantSummaryDto
{
    public int UserId { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public int ScansCount { get; init; }
    public DateTimeOffset? LastScanAt { get; init; }
}
