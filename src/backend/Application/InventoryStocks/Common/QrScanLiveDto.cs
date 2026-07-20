using KuyumSmart.Domain.InventoryStocks;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.InventoryStocks.Common;

/// <summary>
/// Live snapshot of a QR-scan session — sent as the SSE `initial-state` event payload
/// and used to cast incoming SSE events on the frontend. Not exposed as a standalone REST endpoint.
/// </summary>
public sealed record QrScanLiveDto
{
    public string StoreName { get; init; } = string.Empty;

    /// <summary>Category name frozen at scan-open. Null = whole store was counted.</summary>
    public string? CategoryName { get; init; }

    /// <summary>Karat (ayar) scope frozen at scan-open. Null = all karats were counted.</summary>
    public Karat? Purity { get; init; }

    public int? CreatedBy { get; init; }
    public InventoryStockStatus? Status { get; init; }

    /// <summary>Number of Stock-kind snapshot rows (active products in the store at scan-open).</summary>
    public int TotalProducts { get; init; }

    /// <summary>Distinct product IDs scanned so far.</summary>
    public int ScannedUniqueProducts { get; init; }

    public List<ParticipantSummaryDto> Participants { get; init; } = [];
    public List<QrScanItemDto> RecentItems { get; init; } = [];
}
