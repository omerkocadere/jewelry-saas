using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>How identification at the threshold behaves — product choices, not law (the law sets no number for either).</summary>
public sealed class IdentificationOptions
{
    public const string SectionName = "Identification";

    /// <summary>The amount from which a transaction needs identification (Tedbirler Yön. md. 5/1-b): 370.000 TL since
    /// Cumhurbaşkanı Kararı 11845 (RG 07.10.2026). A new decree changes this setting; each fiş records the value it was
    /// judged against.</summary>
    [Range(1, 100_000_000)]
    public decimal ThresholdTry { get; init; } = 370_000m;

    /// <summary>The largest signature image or form photo accepted. The counter scales photos down before sending.</summary>
    [Range(100_000, 20_000_000)]
    public int MaxEvidenceBytes { get; init; } = 5_000_000;

    /// <summary>How far back the counter looks for earlier transactions of the customer to ask "are these linked?".
    /// MASAK SSS 44: there is no fixed window; this is only how far the question reaches.</summary>
    [Range(1, 365)]
    public int LinkedLookbackDays { get; init; } = 30;

    /// <summary>How long a verification taken at the counter stays usable for its transaction.</summary>
    [Range(typeof(TimeSpan), "00:05:00", "02:00:00")]
    public TimeSpan VerificationValidFor { get; init; } = TimeSpan.FromMinutes(30);
}
