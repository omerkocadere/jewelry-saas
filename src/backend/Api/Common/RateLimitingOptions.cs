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

    /// <summary>Anonymous product scan, per client IP — enumerating codes to scrape another tenant's catalog. A
    /// signed-in seller reading the tenant's own pieces spends <see cref="StaffScan"/> instead; a request that asks for
    /// another tenant's catalogue stays here, signed in or not.</summary>
    [ValidateObjectMembers]
    public RateLimit PublicScan { get; init; } = new() { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) };

    /// <summary>
    /// The same scan, read by a signed-in caller for the tenant's own pieces (not <c>codeType=AnyTenant</c>) — a till
    /// sweeping barcodes, a seller counting a shelf with a reader — per user. A seller sweeping a tray reads one to two pieces a
    /// second in bursts, so the public budget would refuse the counter it was never meant for; and a whole tenant sits
    /// behind one address, so counting by network would pool its tills and its customers into one bucket. Sized below <see cref="Global"/> (300 a minute across
    /// every endpoint), which still stands above it.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit StaffScan { get; init; } = new() { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) };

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

    /// <summary>
    /// A signed-in account changing its own password, per user. Each attempt checks the current password, and a wrong
    /// one does not count towards the account's lockout, so a stolen session could otherwise guess the password it does
    /// not know at the global rate. The owner changes it once and retries a typo or two.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PasswordChange { get; init; } = new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) };

    /// <summary>
    /// An admin resetting another account's password, per user. Each reset sets a password with no current one and ends
    /// that account's sessions, so a session that is not its admin's could take a whole staff's accounts in a minute. An
    /// admin resets one or two at a time, a few for a new store.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PasswordReset { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) };

    /// <summary>
    /// A TV opening a pairing code, per client network. Each code holds server memory for ten minutes; a TV
    /// opens one every ten minutes, and a tenant setting up ten TVs opens ten at once. Polling for a claim is
    /// not counted here — it holds nothing and answers only to the code's own secret.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PriceScreenCode { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) };

    /// <summary>
    /// A tenant admin claiming a TV's code, per user. A jeweler types a code or two; a script guessing codes
    /// that other tenants' TVs are showing types hundreds.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PriceScreenClaim { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) };

    /// <summary>
    /// Saving an integration's credentials (ikas), per tenant. Each attempt calls the channel with the typed
    /// credentials; a wrong secret tried over and over is how a tenant trips ikas's error-rate block (over 25% failed
    /// calls in an hour locks the app out for an hour) and how a script would probe secrets through us. An owner
    /// connects once and retries a typo or two.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit IntegrationCredentials { get; init; } =
        new() { PermitLimit = 5, Window = TimeSpan.FromMinutes(10) };

    /// <summary>
    /// A platform admin saving a tenant's PayFlex account, per user. Each attempt logs in at PayFlex with the typed
    /// password and asks it for every prefix; a wrong password tried over and over — a retry loop, a script, a stolen
    /// session — can get the tenant's institution locked, or this server's address blocked by PayFlex. An admin sets up
    /// a few tenants in a row and retries a typo or two. Per user rather than per tenant: the caller has no tenant, and
    /// the budget follows whoever is typing.
    /// </summary>
    [ValidateObjectMembers]
    public RateLimit PlatformCredentials { get; init; } = new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) };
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
