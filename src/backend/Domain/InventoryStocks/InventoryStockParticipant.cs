using KuyumSmart.Domain.Common;

namespace KuyumSmart.Domain.InventoryStocks;

/// <summary>
/// A user actively participating in a QR-scan inventory session. The composite primary key
/// <c>(InventoryStockId, UserId)</c> guarantees a user can join a given session only once.
/// Tracks per-participant activity (last scan, total scans) so the UI can surface contribution
/// stats and detect idle participants.
/// </summary>
public class InventoryStockParticipant : ITenantEntity
{
    public int InventoryStockId { get; set; }
    public int UserId { get; set; }
    public int TenantId { get; set; }

    public DateTime JoinedAt { get; set; }
    public DateTime? LastScanAt { get; set; }
    public int ScansCount { get; set; }

    public virtual InventoryStock InventoryStock { get; set; } = null!;
    public virtual IUser? User { get; set; }
}
