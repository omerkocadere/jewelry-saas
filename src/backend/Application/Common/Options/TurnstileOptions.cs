using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Cloudflare Turnstile bot-protection for the anonymous registration endpoint. Turnstile is a
/// low-friction human-verification widget: the frontend renders it and every registration carries a
/// one-time token the backend verifies against Cloudflare before minting a tenant and its welcome
/// credits. This is the guard that keeps the free-credit grant from being farmed by scripted sign-ups —
/// per-IP rate limiting alone can't stop that (attackers rotate IPs cheaply), so verification runs per
/// request, on the token itself.
/// <para>
/// Two secret keys, selected by environment (mirrors the ProdConnection/TestConnection split in
/// <c>DatabaseServiceExtensions</c>): non-Production uses <see cref="TestSecretKey"/> — Cloudflare's
/// always-pass dummy, committed; Production uses <see cref="ProdSecretKey"/>, supplied via the
/// <c>Turnstile__ProdSecretKey</c> environment variable (server .env), never committed. Distinct names
/// mean the prod secret sitting in a shared .env never overrides dev.
/// </para>
/// </summary>
public sealed class TurnstileOptions : IValidatableObject
{
    public const string SectionName = "Turnstile";

    /// <summary>Master switch. When off, verification is skipped entirely (treated as passed).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Secret for non-Production (dev/staging). Cloudflare's always-pass test key; safe to commit.</summary>
    public string TestSecretKey { get; init; } = string.Empty;

    /// <summary>Secret for Production. Supplied via <c>Turnstile__ProdSecretKey</c> in the server .env; never committed.</summary>
    public string ProdSecretKey { get; init; } = string.Empty;

    /// <summary>Cloudflare siteverify endpoint. Overridable only for testing.</summary>
    [Url]
    public string VerifyUrl { get; init; } = "https://challenges.cloudflare.com/turnstile/v0/siteverify";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Fail fast at startup: enabled Turnstile with neither key set would silently reject every sign-up.
        if (Enabled && string.IsNullOrWhiteSpace(TestSecretKey) && string.IsNullOrWhiteSpace(ProdSecretKey))
            yield return new ValidationResult(
                "Turnstile is enabled but neither TestSecretKey nor ProdSecretKey is configured.",
                [nameof(ProdSecretKey)]
            );
    }
}
