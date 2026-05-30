namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// Represents a single scanned item within a QR-scan inventory session.
/// Used by both the live-query response and the real-time SSE event payload,
/// so the frontend receives a consistent shape from both channels.
/// </summary>
public sealed record QrScanItemDto(
    string ProductCode,
    string? ImageUrl,
    bool IsDuplicate,
    string? ScannedByUserName,
    int? ScannedByUserId,
    DateTimeOffset ScannedAt
);
