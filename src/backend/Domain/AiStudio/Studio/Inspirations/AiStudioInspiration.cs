namespace KuyumSmart.Domain.AiStudio.Studio.Inspirations;

/// <summary>
/// One curated exemplar render in the platform-wide inspiration gallery. A SuperAdmin promotes a finished
/// <see cref="AiStudioAsset"/> into this table; every tenant then browses the gallery and can render the same
/// look onto their OWN product ("generate one like this", which reuses the recipe-reuse path).
///
/// <para><b>Platform-owned, deliberately NOT <see cref="ITenantEntity"/>.</b> The gallery is one shared catalog,
/// like <see cref="Directions.CreativeDirection"/> — no global tenant filter applies and none should. Per-tenant
/// state lives in <see cref="AiStudioInspirationFavorite"/>, not here.</para>
///
/// <para><b>The image is a COPY, not a reference.</b> <see cref="AssetKey"/> points at the platform's own S3
/// object (server-side copy at promotion time) and every recipe field below is copied verbatim from the source
/// asset. Nothing here reads back from <c>AiStudioAssets</c> at render time, which is what lets an inspiration
/// outlive the source asset's soft delete — and the source tenant's deletion entirely.</para>
///
/// <para><b>The source tenant is never disclosed.</b> <see cref="SourceTenantId"/> and
/// <see cref="SourceAssetId"/> exist for audit and for the SuperAdmin curation screen only. No tenant-reachable
/// DTO carries them, and none may be added: the promoted image already shows another jeweler's real piece, so
/// naming its owner is the difference between "an example" and "your competitor's inventory".</para>
///
/// <para><b>The source PHOTOGRAPH is disclosed, and that is why promotion is narrowed to one tenant.</b>
/// <see cref="SourceAssetKey"/> reaches the tenant gallery, so the raw product shot behind each tile is visible to
/// every jeweler on the platform. That is only defensible while every promotable asset is the platform's own, which
/// <c>AiStudioInspirationOptions.ShowcaseTenantId</c> makes a precondition of promotion rather than a habit of the
/// curator. Widen that option and this disclosure widens with it — the two move together.</para>
///
/// Soft-deletable (<see cref="FullAuditableEntity{T}"/>) for the same reason the assets are: a curator's misclick
/// must be recoverable, and a de-listed inspiration must not orphan the <c>AiStudioJob.SourceInspirationId</c>
/// rows that point back at it.
/// </summary>
public sealed class AiStudioInspiration : FullAuditableEntity<int>
{
    // ── The platform's own copy of the image ──────────────────────────────────

    /// <summary>Full S3 object key of the platform's copy (<c>ai-studio/inspirations/{guid}.webp</c>). A fresh
    /// versioned key per promotion, never the source asset's key — the source may be deleted at any time.</summary>
    public string AssetKey { get; set; } = string.Empty;

    /// <summary>
    /// Platform copy of the PRODUCT PHOTOGRAPH the promoted render started from, shown on the gallery tile beside
    /// the render so a jeweler can see the before/after rather than guess at it.
    ///
    /// <para>A copy for the same reason <see cref="AssetKey"/> is one, and it is not optional reasoning: the
    /// original lives on the source job's <c>SourceImageKey</c>, inside a tenant's own prefix, and that job is
    /// soft-deletable and one day purgeable. Pointing a platform-wide tile at it would break the tile the first
    /// time a jeweler tidied their library.</para>
    ///
    /// <para>Null on every row promoted before this column existed, and on any row whose source job carried no
    /// source key. The tenant DTO simply omits the thumbnail then — a missing before-image costs a tile nothing,
    /// so there is no backfill and no migration of old rows.</para>
    /// </summary>
    public string? SourceAssetKey { get; set; }

    // ── Provenance: audit only, never on a tenant-reachable DTO ───────────────

    /// <summary>Tenant that generated the source image. Named <c>SourceTenantId</c> and not <c>TenantId</c> on
    /// purpose: every tenant convention in the stack (the global query filter, <c>TenantEntityInterceptor</c>,
    /// the automatic index) keys off the <see cref="ITenantEntity"/> marker, and a reader must never mistake
    /// this column for ownership. It is provenance, and it is never disclosed to another tenant.</summary>
    public int SourceTenantId { get; set; }

    /// <summary>The promoted asset's id. Plain scalar — no FK, no navigation — for the same reason as
    /// <see cref="AiStudioJob.SourceRecipeAssetId"/>: the asset is soft-deletable and could later be purged, and
    /// this row must survive that. Also backs the "already promoted" unique index. Null only for a row whose
    /// source was purged.</summary>
    public int? SourceAssetId { get; set; }

    // ── The recipe: copied at promotion, never re-read from the asset ─────────

    /// <summary>The creative direction the source variation was rendered with. Drives the gallery's scene filter
    /// and is taken as provenance when a tenant reproduces it — deliberately NOT re-validated against the active
    /// catalog, so a later deactivation cannot retroactively break curated rows.</summary>
    public string CreativeDirectionKey { get; set; } = string.Empty;

    /// <summary>The structured <c>RenderRecipe</c> re-applied when a tenant renders "one like this".
    /// <para>Its <c>UserDirection</c> is rewritten at promotion time from the curator's reviewed value, NOT copied
    /// blindly: the source jeweler may have typed a brand, a store name or a campaign line there, and reproduce
    /// deliberately carries user direction forward — which would replay that text into every other tenant's
    /// prompt. Nothing downstream can catch it, because it never appears in a response.</para></summary>
    public string RecipeJson { get; set; } = string.Empty;

    /// <summary>The full positive prompt that produced the source variation. Audit parity with
    /// <see cref="AiStudioAsset.ComposedPrompt"/>; the render path uses <see cref="RecipeJson"/>.</summary>
    public string ComposedPrompt { get; set; } = string.Empty;

    /// <summary>Provider model id that rendered the source variation.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>Seed of the source variation. Audit only — a reproduction runs against a different product image,
    /// so the seed cannot reproduce the pixels.</summary>
    public long Seed { get; set; }

    /// <summary>Channel the source variation was produced for. Recorded for curation display; a reproduction
    /// takes its channel from the NEW job, exactly as recipe-reuse already does.</summary>
    public AiStudioChannel Channel { get; set; }

    public AiImageTier Tier { get; set; }

    public JewelryType JewelryType { get; set; }

    public AngleFreedom Angle { get; set; }

    // ── Curation ──────────────────────────────────────────────────────────────

    /// <summary>Optional curator-written caption for this one image, shown under its gallery tile. Null when the
    /// curator did not name it — the picture is what the tile is for, and the scene badge already labels the look,
    /// so a made-up title would say less than no title at all.</summary>
    public string? Title { get; set; }

    /// <summary>Optional curator note — internal guidance, shown on the curation screen only.</summary>
    public string? Note { get; set; }

    /// <summary>When false, hidden from the tenant gallery. De-listing rather than deleting keeps existing job
    /// history resolvable.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The curator's own gallery position: 1-based, gap-free, and global across the whole gallery. The number
    /// stored here IS the number the curation screen shows and the curator types — there is no separate display
    /// position to keep in sync.
    ///
    /// <para><b>This column was dropped once and is back on different terms.</b> The earlier version could only
    /// break ties underneath the most-used ordering, so the moment usage accrued it stopped affecting anything —
    /// a control that silently did nothing. It is now the PRIMARY sort key of the gallery's "newest" view, where
    /// nothing outranks it, and only a secondary key under <see cref="UseCount"/> in the default view. The
    /// curator's ordering can therefore never become a no-op.</para>
    ///
    /// <para><b>It is also what keeps the gallery from ossifying</b> — the job a 30-day "recently added" window
    /// used to do. A most-used ordering feeds on itself: the top rows are used because they are on top and stay
    /// on top because they are used, so a newly curated look starts at zero uses, sorts last and is never seen.
    /// Promotion writes the new row at position 1 and shifts the rest down, so the newest look leads the "newest"
    /// view by default, with no window to age out of and no curator action required.</para>
    ///
    /// <para><b>Density is the invariant.</b> Promotion shifts every other row +1; moving a row renumbers the
    /// block between its old and new position; deleting one closes the gap behind it. Every write is a single
    /// set-based statement, so "position N" always means the Nth tile. A gallery of this size (tens to low
    /// hundreds of rows) makes that far cheaper than the sparse-rank schemes built for million-row lists.</para>
    /// </summary>
    public int SortOrder { get; set; }

    // ── Usage ─────────────────────────────────────────────────────────────────

    /// <summary>How many jobs have been started from this inspiration — the gallery's default sort, most first.
    /// <para>Denormalized on purpose: the sort has to happen in SQL over the whole table, and counting a join
    /// table per row would make the gallery's one hot query a grouped scan. Incremented once per JOB (not per
    /// variation) at job-creation time, atomically via <c>ExecuteUpdateAsync</c> — see the create handler for why
    /// no other point works.</para></summary>
    public int UseCount { get; set; }

    public ICollection<AiStudioInspirationFavorite> Favorites { get; set; } = [];
}
