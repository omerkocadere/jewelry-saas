using KuyumSmart.Application.Common.UserNames;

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
    // True when the scanned product is NOT in this scan's Stock baseline — i.e. outside the
    // counted scope (a different store, or a different category for a category-scoped scan).
    // The baseline already encodes the scope, so this single flag covers both dimensions.
    // Out-of-scope reads are still recorded (they materialise as Surplus at finalize) but must
    // NOT advance the live progress bar, which only tracks in-scope products.
    bool IsSurplus,
    UserDisplay? ScannedBy,
    int? ScannedByUserId,
    DateTimeOffset ScannedAt
);
