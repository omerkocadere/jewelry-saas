namespace KuyumSmart.Infrastructure.Services.AiStudio.Providers;

/// <summary>Pixel dimensions of a remote image, read from its header alone.</summary>
public readonly record struct PixelSize(int Width, int Height)
{
    public int LongEdge => Math.Max(Width, Height);
}

/// <summary>
/// Reads the upscale source's dimensions — one ranged header GET through the plain, unauthenticated IO client.
/// Handed to the dialect as a delegate rather than a value so a vendor whose upscaler needs a factor can ask for
/// them, while a vendor whose upscaler takes none never pays for the probe at all.
/// </summary>
public delegate Task<PixelSize> SourceProbe(CancellationToken cancellationToken);

/// <summary>Opaque, vendor-owned handle to ONE in-flight queue request. The orchestrator only carries it from
/// submit to poll and logs <see cref="Id"/>; only the dialect that minted it ever interprets it.</summary>
public abstract record QueueTicket(string Id);

/// <summary>
/// WHY a submit was refused. One value, not a pair of bools, because the interesting question is not only
/// "retry?" but "whose problem is it?" — and the two answers are not independent.
/// </summary>
public enum RejectionKind
{
    /// <summary>THIS request was refused: unsupported model, malformed payload, moderation. A different request —
    /// another tenant's, or the same tenant with another prompt — may still succeed. Nothing to escalate, and
    /// re-sending the identical body just buys an identical failure.</summary>
    Request,

    /// <summary>The vendor ACCOUNT cannot serve ANY request: balance exhausted, key revoked or expired. KuyumSmart
    /// bills every tenant through ONE vendor account, so this is never one job's bad luck — the next job of every
    /// tenant on the instance fails the same way until an operator tops up or rotates the key. Retrying is
    /// pointless; being loud is the entire point.</summary>
    Account,

    /// <summary>Transient: rate limit, or a vendor-side fault. Worth exactly one more attempt.</summary>
    Transient,
}

/// <summary>The outcome of submitting one request.</summary>
public abstract record SubmitOutcome
{
    private SubmitOutcome() { }

    /// <summary>Accepted: the request is in the vendor's queue and MAY already be billed. Never re-submitted.</summary>
    public sealed record Queued(QueueTicket Ticket) : SubmitOutcome;

    /// <summary>
    /// A DEFINITIVE rejection: the vendor answered the submit with an error, so the request never entered the
    /// queue and nothing was billed — the one class where a silent re-submit cannot double-bill. A submit that
    /// THREW is ambiguous instead and must propagate out of <see cref="IAiImageDialect.SubmitAsync"/>, where the
    /// orchestrator turns it into a failure without retrying (the §12 double-billing guard).
    /// </summary>
    public sealed record Rejected(int Code, string Body, RejectionKind Kind) : SubmitOutcome
    {
        /// <summary>Derived, never stored: exactly one kind is worth a second attempt. Deriving it keeps
        /// "transient" and "retryable" from drifting into two facts that can disagree.</summary>
        public bool Retryable => Kind is RejectionKind.Transient;
    }
}

/// <summary>The outcome of one poll of a queued request.</summary>
public abstract record PollOutcome
{
    private PollOutcome() { }

    /// <summary>Still queued or running — keep polling until the deadline.</summary>
    public sealed record Pending : PollOutcome
    {
        public static readonly Pending Instance = new();
    }

    /// <summary>
    /// Finished. <paramref name="ImageUrls"/> are externally fetchable result URLs, in result order.
    /// <para><paramref name="VendorCredits"/> is what THE VENDOR billed for this one request, in the vendor's own
    /// credit unit — never our tenant-facing credit (<c>AiStudioJob.CreditsCharged</c>), which is a separate
    /// price list. Null when the vendor does not report a cost on its status read, which is why it is optional:
    /// only kie returns one today, and a dialect that has nothing to say simply omits it.</para>
    /// </summary>
    public sealed record Completed(IReadOnlyList<string> ImageUrls, decimal? VendorCredits = null) : PollOutcome;

    /// <summary>A TERMINAL vendor-side failure (kie's <c>state=="fail"</c>, or a non-retriable status on the
    /// read). Fails the call immediately instead of burning the rest of the poll window and then mis-reporting a
    /// moderation or validation rejection as a timeout.
    /// <para><paramref name="Kind"/> carries the same classification a rejected SUBMIT does, because the same
    /// faults surface here: a key revoked or a balance drained AFTER a batch of submits were accepted is first
    /// seen on the poll. Without it every poll failure read as <c>Request</c>, so an account outage told each
    /// jeweler to "try a different creative direction" and raised no operator alert at all.</para></summary>
    public sealed record Failed(string Code, string Message, RejectionKind Kind = RejectionKind.Request)
        : PollOutcome;
}

/// <summary>
/// Everything vendor-specific about ONE queue-based image API: which model ids it uses, how a request body is
/// shaped, how a job is submitted, and how its state is read.
/// <para>
/// It deliberately owns NO policy. Retry counts, deadlines, <see cref="Common.ResultBoundary"/> discipline,
/// concurrency, stream ownership, image download and re-encoding all live exactly once, in
/// <see cref="QueuedImageProvider"/> — which is what lets a second vendor be a few hundred lines of wire
/// dialect rather than a second copy of the pipeline.
/// </para>
/// </summary>
public interface IAiImageDialect
{
    /// <summary>Which <c>AiStudio:Provider</c> value selects this dialect. Also the discriminator
    /// <see cref="ImageModelCatalog"/> uses, so two vendors' similarly-named models never cross-resolve.</summary>
    AiImageProviderKind Vendor { get; }

    /// <summary>Edit model id for a quality tier — read LIVE from options, so a model change lands on the next
    /// job with no restart.</summary>
    string EditModelFor(Domain.AiStudio.Studio.AiImageTier tier);

    /// <summary>Pixel-upscale model id, read live.</summary>
    string UpscaleModelId { get; }

    /// <summary>Background-removal model id, or blank when this vendor has none configured — the orchestrator
    /// then reports the cutout path as unavailable instead of calling a model that does not exist.</summary>
    string BackgroundRemovalModelId { get; }

    /// <summary>Vendor-shaped input for the cutout call.</summary>
    object BuildBackgroundRemovalInput(string imageUrl);

    /// <summary>
    /// Builds the upscale input. Async because a vendor whose upscaler takes a factor must first probe the
    /// source dimensions, while one that takes no factor simply ignores <paramref name="probe"/> and never
    /// issues the request.
    /// </summary>
    Task<object> BuildUpscaleInputAsync(string imageUrl, SourceProbe probe, CancellationToken cancellationToken);

    /// <summary>Submits one request. Returns <see cref="SubmitOutcome.Rejected"/> for a definitive rejection;
    /// THROWS for anything ambiguous (transport fault, lost response) so the orchestrator never re-submits it.</summary>
    Task<SubmitOutcome> SubmitAsync(string modelId, object input, CancellationToken cancellationToken);

    /// <summary>Reads one queued request's state. Throws only on a transport fault (the orchestrator treats that
    /// as transient and keeps polling); a vendor-REPORTED failure comes back as
    /// <see cref="PollOutcome.Failed"/>.</summary>
    Task<PollOutcome> PollAsync(QueueTicket ticket, CancellationToken cancellationToken);
}

/// <summary>
/// What every dialect does with a failed exchange's body: keep enough of it to say WHY the call failed, and
/// never let reading it become a second failure.
/// <para>Vendor-neutral on purpose, and here rather than inside one vendor's dialect: reading an HTTP body has
/// nothing to do with fal's or kie's wire format, and a dialect that had to reach into a sibling vendor for it
/// would break the moment that vendor was dropped — and would leave the third vendor with no obvious home to
/// look in.</para>
/// </summary>
internal static class VendorErrorBody
{
    /// <summary>Enough of a body to identify the fault in a log line, short enough not to flood it. Vendor error
    /// payloads are prose plus a code; the useful part is always at the front.</summary>
    private const int MaxLength = 600;

    /// <summary>Clamps a body already in hand — used where the response was read for parsing and turned out to
    /// carry an error verdict (kie answers 200 and puts the real status in the envelope).</summary>
    internal static string Clamp(string body) => body.Truncate(MaxLength);

    /// <summary>Best-effort read of an error response. Swallows its own faults so a body-read problem can never
    /// mask the original failure — the status code is already known and is the more important half.</summary>
    internal static async Task<string> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return Clamp(await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (Exception)
        {
            return "<unavailable>";
        }
    }
}
