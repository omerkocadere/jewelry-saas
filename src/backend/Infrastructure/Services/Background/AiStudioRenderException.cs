namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>
/// A handled render failure on its way to <c>FailJobAsync</c>, carrying the <see cref="Error"/> ITSELF rather
/// than a string built from it.
/// </summary>
/// <remarks>
/// The pipeline is written as straight-line code and unwinds through one catch, so an exception is the natural
/// carrier. What it used to carry was the problem: every site threw
/// <c>InvalidOperationException($"[{step}] {error.Code}: {error.DeveloperMessage}")</c>, which flattened a
/// structured <see cref="Error"/> into prose the instant it was raised. By the time the catch saw it, the code
/// existed only as a substring — so the job row could store nothing but developer text, and that text was the
/// only thing the frontend had to show a jeweler. Keeping the <see cref="Error"/> intact is what lets the row
/// store a CODE, and the code is what gets translated per reader.
/// <para>
/// <see cref="Exception.Message"/> keeps the exact historical format, because it is still the right thing for
/// logs and for the job's developer-facing <c>FailureReason</c>.
/// </para>
/// </remarks>
/// <param name="error">The structured error; its code becomes the job's <c>FailureCode</c>.</param>
/// <param name="step">Pipeline step, e.g. "render" or "source-download".</param>
/// <param name="detail">Optional extra context for the developer text only — never part of the code.</param>
public sealed class AiStudioRenderException(Error error, string step, string? detail = null)
    : Exception(Describe(error, step, detail))
{
    /// <summary>The one place the developer-facing text is formatted. Also used by the pre-pipeline guards
    /// (interrupted, never-started), which fail a job WITHOUT throwing — they have nothing to unwind from — but
    /// must still write a <c>FailureReason</c> in the same shape.</summary>
    public static string Describe(Error error, string step, string? detail = null) =>
        detail is null
            ? $"[{step}] {error.Code}: {error.DeveloperMessage}"
            : $"[{step}] {detail} — {error.Code}: {error.DeveloperMessage}";

    /// <summary>The structured error. Its <c>Code</c> is stored on the job and resolved to the jeweler's own
    /// language on every read.</summary>
    public Error Error { get; } = error;

    /// <summary>Which pipeline step raised it ("render", "source-download", "credit-charge"). Diagnostic only —
    /// it is part of the message, never part of the code.</summary>
    public string Step { get; } = step;
}
