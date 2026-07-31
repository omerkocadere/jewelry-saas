namespace KuyumSmart.Domain.AiStudio.Studio.Events;

/// <summary>
/// One append-only analytics fact: "this asset, born with these cards, had this happen to it". Denormalizes
/// the asset's birth identity (creative direction/channel/…) onto every row so the analytics survive
/// the asset's lifecycle (soft delete, future schema drift) and aggregate without JSON parsing. Never updated, never
/// user-facing; read only by the SuperAdmin like-rate statistics. Deliberately NOT auditable — OccurredAt is
/// the only timestamp that matters and the writer is always the system.
/// </summary>
public sealed class AiStudioAssetEvent : BaseEntity<long>, ITenantEntity
{
    public int TenantId { get; set; }

    /// <summary>The variation this fact is about. Plain reference (no FK) — analytics must outlive the asset.</summary>
    public int AssetId { get; set; }

    /// <summary>The job that produced the variation — enables per-job/per-set analysis later.</summary>
    public int JobId { get; set; }

    public AiStudioAssetEventType EventType { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    // ─── Birth identity snapshot (copied once from the asset + its recipe at write time) ───────────

    /// <summary>Creative direction key (e.g. "gift-box") — stable identifier, the primary analytics dimension.</summary>
    public string CreativeDirectionKey { get; set; } = string.Empty;

    public AiStudioChannel Channel { get; set; }

    /// <summary>The job's jewelry type; Unknown forms its own honest "Belirsiz" bucket in the stats.</summary>
    public JewelryType JewelryType { get; set; }
}
