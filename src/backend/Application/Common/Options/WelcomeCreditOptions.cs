using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Automatic AI Studio welcome-credit gift for every trial tenant (user decision, 2026-07-06:
/// try-before-you-buy onboarding) — granted on both self-service registration and SuperAdmin provisioning,
/// but only when the tenant starts on a trial. Minted as a promo <c>CreditLot</c> inside the
/// tenant-provisioning transaction. Short-lived by design — a gift should create urgency, not sit on the
/// balance sheet for a year like a purchased package. Lives in Application (not AiStudioOptions/Infrastructure)
/// because <c>TenantProvisioningService</c> consumes it.
/// </summary>
public sealed class WelcomeCreditOptions
{
    public const string SectionName = "AiStudio:WelcomeCredit";

    /// <summary>Master switch — off mints nothing, no other behavior changes.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Credits gifted to a new trial tenant (spec §13: 100).</summary>
    [Range(1, 10_000)]
    public int Credits { get; init; } = 100;

    [Range(1, 365)]
    public int ValidityDays { get; init; } = 30;
}
