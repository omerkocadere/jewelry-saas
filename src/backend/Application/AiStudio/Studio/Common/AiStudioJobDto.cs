using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Application.AiStudio.Studio.Common;

/// <summary>Progress snapshot of a render job; the frontend polls this until the status is terminal.</summary>
/// <remarks>
/// This is also the RESUME contract: the studio page asks for the caller's in-flight job on load
/// (<c>GET jobs/active</c>) and restarts polling from what it gets back, so everything needed to rebuild the
/// "a render is running" UI from nothing lives here — the id to keep polling, the channel to shape the
/// skeletons, the kind to word them. One DTO serves both reads; a separate "active job" shape would be a
/// second contract saying the same thing.
/// </remarks>
public sealed record AiStudioJobDto
{
    /// <summary>The job's own id. Carried so a page that lost its client-side state (refresh, new tab, app
    /// restart) can resume polling <c>jobs/{id}</c> from the active-job read alone.</summary>
    public int Id { get; init; }

    public AiStudioJobStatus Status { get; init; }

    /// <summary>
    /// Why the job failed, in the CALLER'S language, ready to render as-is. Null unless the status is Failed.
    /// <para>
    /// The job's developer-facing <c>FailureReason</c> is deliberately NOT on this contract. It used to be, and
    /// the template rendered it straight to the jeweler — so a shared-account billing fault reached a shop owner
    /// as "AiStudio.Provider.AccountUnusable: The image provider account cannot serve requests…", alongside raw
    /// vendor error bodies, S3 operation names and model ids. That text is for logs; it now travels there
    /// (<c>LogJobFailed</c> carries the reason in its message) and stays out of the API response.
    /// </para>
    /// </summary>
    public string? FailureMessage { get; init; }

    /// <summary>The stable <c>Error.Code</c> behind <see cref="FailureMessage"/> — safe to show, safe to quote to
    /// support, and the same string in every language. Lets the frontend branch on a specific failure (a retry
    /// affordance for a transient one, none for an account fault) without matching translated prose.</summary>
    public string? FailureCode { get; init; }

    /// <summary>Output channel — aspect ratio and quality tier. Lets a resumed page draw the pending
    /// skeletons in the job's real shape instead of falling back to a square placeholder.</summary>
    public AiStudioChannel Channel { get; init; }

    /// <summary>Render / Edit / Upscale. A resumed page words its progress state from this (an upscale
    /// produces one master, not a variation set).</summary>
    public AiStudioJobKind Kind { get; init; }

    /// <summary>The library asset this job works FROM — set for Edit and Upscale, null for a plain Render.
    /// <para>On the resume contract because an Edit/Upscale job's progress belongs to a specific image, and the
    /// page showing it is a grid: the library marks the tile being upscaled, and after a refresh
    /// <see cref="Kind"/> alone can only say "something is upscaling" — leaving the mark off the one tile it
    /// applies to, while the tile still carried it before the refresh. The id is the only thing that closes
    /// that gap, and it is already on the job row.</para></summary>
    public int? SourceAssetId { get; init; }

    /// <summary>How many variations the job REQUESTED. A Completed job may deliver fewer (partial success —
    /// the failed slots were refunded per-variation); the frontend compares this against
    /// <see cref="Assets"/>.Count to show the "X/Y delivered, rest refunded" notice and a retry action.</summary>
    public int VariationCount { get; init; }

    public IReadOnlyList<AiStudioAssetDto> Assets { get; init; } = [];
}
