using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Api.Common;

/// <summary>
/// The request budgets behind every rate limiter, bound from the <c>"RateLimiting"</c> section and validated at
/// startup. Each budget is <see cref="RateLimit.PermitLimit"/> requests per <see cref="RateLimit.Window"/>; the
/// defaults are the production values, and each says which threat it is sized against — change a number with that
/// threat in mind.
/// <para>
/// Read once, when the pipeline is built: the limiters cache a bucket per partition and never re-read their options,
/// so a changed value takes effect on the next app restart, not on a configuration reload.
/// </para>
/// <para>
/// Every budget carries <see cref="ValidateObjectMembersAttribute"/>, which is what makes <c>ValidateDataAnnotations</c>
/// descend into it — a budget without one boots unchecked.
/// </para>
/// </summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Every endpoint, per signed-in user or else per client IP — a volumetric-abuse / DoS backstop, not
    /// billing fairness. Per user rather than per tenant, so a busy store with several staff running QR inventory scans
    /// at once (one HTTP POST per scanned item) doesn't share one bucket and trip itself.</summary>
    [ValidateObjectMembers]
    public RateLimit Global { get; init; } = new() { PermitLimit = 300, Window = TimeSpan.FromMinutes(1) };

    /// <summary>Login, per client IP — brute force and credential stuffing. Per-account lockout is Identity's job.</summary>
    [ValidateObjectMembers]
    public RateLimit Login { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) };

    /// <summary>Anonymous registration, per client IP — tenant farming that mints real-money fal.ai welcome
    /// credits.</summary>
    [ValidateObjectMembers]
    public RateLimit Register { get; init; } = new() { PermitLimit = 5, Window = TimeSpan.FromHours(1) };

    /// <summary>Anonymous product scan, per client IP — enumerating codes to scrape another tenant's catalog.</summary>
    [ValidateObjectMembers]
    public RateLimit PublicScan { get; init; } = new() { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) };

    /// <summary>The RFID handheld's product image, per client IP. Same threat as the scan, separate budget: the
    /// terminal pulls one photo per scanned tag, so the scan budget would break a routine shelf sweep. Sized for
    /// several terminals counting stock behind one NAT'd store IP, which is why it sits just under
    /// <see cref="Global"/>. Rate is not the access control here — the unguessable ShortCode and the device key
    /// are.</summary>
    [ValidateObjectMembers]
    public RateLimit PublicImage { get; init; } = new() { PermitLimit = 240, Window = TimeSpan.FromMinutes(1) };

    /// <summary>AI Studio job creation, per tenant (the billing unit) — bursting the credit-costing, GPU-backed render
    /// queue within an existing balance.</summary>
    [ValidateObjectMembers]
    public RateLimit AiGeneration { get; init; } = new() { PermitLimit = 15, Window = TimeSpan.FromMinutes(1) };

    /// <summary>forgotPassword and resendConfirmationEmail, per client IP — inbox-bombing a victim.</summary>
    [ValidateObjectMembers]
    public RateLimit SensitiveEmail { get; init; } = new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) };

    /// <summary>
    /// A TV asking for a pairing code and polling whether it was claimed — anonymous, so per address. A
    /// TV polls every four seconds (15 a minute); the budget leaves room for a shop pairing two at once.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PriceScreenPairing { get; init; } = new() { PermitLimit = 40, Window = TimeSpan.FromMinutes(1) };
}

/// <summary>A request budget: <see cref="PermitLimit"/> requests per <see cref="Window"/>.</summary>
/// <remarks>The ranges keep the limiter's refill interval (<c>Window / PermitLimit</c>) a positive, meaningful span —
/// the token bucket refuses a zero one at the first request, long after startup.</remarks>
public sealed class RateLimit
{
    [Range(1, 100_000)]
    public int PermitLimit { get; init; }

    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan Window { get; init; }
}
