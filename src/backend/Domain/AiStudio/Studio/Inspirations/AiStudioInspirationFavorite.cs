namespace KuyumSmart.Domain.AiStudio.Studio.Inspirations;

/// <summary>
/// One tenant's star on one gallery inspiration. The gallery itself is platform-owned and shared, so "my
/// favorites" cannot live on <see cref="AiStudioInspiration"/> the way <c>IsFavorite</c> lives on an asset —
/// every tenant would be writing the same flag.
///
/// <para>The <c>(TenantId, InspirationId)</c> pair IS the identity — a composite primary key, no surrogate id and
/// no base class (precedent: <c>InventoryStockParticipant</c>). That makes "one star per tenant per inspiration"
/// a database guarantee rather than a handler check, and it turns star/unstar into a plain
/// <c>Add</c>/<c>Remove</c> with nothing to reconcile.</para>
///
/// <para>Hard delete, not soft: a star is a preference, not paid content, and un-starring means the row should
/// stop existing. It is <see cref="ITenantEntity"/> so the global tenant filter scopes reads and a new star takes
/// the scope's <see cref="TenantId"/> as it is added — one tenant can never see or write another's stars.</para>
/// </summary>
public sealed class AiStudioInspirationFavorite : ITenantEntity
{
    public int TenantId { get; set; }

    public int InspirationId { get; set; }

    /// <summary>When the star was set, and the sort key of the gallery's favorites view — most recently starred
    /// first. Carried from the start for exactly this, which is why that view arrived without a migration.</summary>
    public DateTimeOffset FavoritedAt { get; set; }

    public AiStudioInspiration? Inspiration { get; set; }
}
