using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// A user who participated in an inventory scan session (RFID or QR). The composite primary key
/// <c>(InventoryStockId, UserId)</c> guarantees a user can appear in a given session only once.
/// Tracks per-participant activity (last scan, total scans) so the UI can surface contribution
/// stats and detect idle participants.
/// </summary>
public class InventoryStockParticipant : ITenantEntity
{
    /// <summary>The tenant of the count it belongs to, held to it by the database.</summary>
    public int TenantId { get; set; }

    public int InventoryStockId { get; set; }
    public int UserId { get; set; }

    public DateTimeOffset JoinedAt { get; set; }
    public DateTimeOffset? LastScanAt { get; set; }
    public int ScansCount { get; set; }

    public virtual InventoryStock InventoryStock { get; set; } = null!;
    public virtual IUser? User { get; set; }
}
