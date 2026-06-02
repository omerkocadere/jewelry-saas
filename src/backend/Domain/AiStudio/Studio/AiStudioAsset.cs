namespace KuyumSmart.Domain.AiStudio.Studio;

/// <summary>
/// One generated variation belonging to an <see cref="AiStudioJob"/>. Each asset is a stored WebP in S3
/// and a tenant-scoped library item. Assets can be exported in several sizes or linked into a product's
/// image gallery (see the AI Studio library endpoints).
/// </summary>
public sealed class AiStudioAsset : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int JobId { get; set; }

    /// <summary>Full S3 object key of the stored variation (e.g. <c>ai-studio/5/123/2.webp</c>).</summary>
    public string AssetKey { get; set; } = string.Empty;

    /// <summary>1-based position within the job's variation set.</summary>
    public int VariationIndex { get; set; }

    public AiStudioJob? Job { get; set; }
}
