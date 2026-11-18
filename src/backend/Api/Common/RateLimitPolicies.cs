namespace KuyumSmart.Api.Common;

/// <summary>
/// Names of the named rate-limit policies registered by <see cref="RateLimitingExtensions.AddRateLimiting"/>.
/// Attach one with <c>.RequireRateLimiting(RateLimitPolicies.Login)</c>; it chains on top of the global limiter, and
/// both must admit the request. What each one guards against, and its budget, lives in
/// <see cref="RateLimitingOptions"/>.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>The login endpoint, per client IP.</summary>
    public const string Login = "login";

    /// <summary>Anonymous self-service registration, per client IP.</summary>
    public const string Register = "register";

    /// <summary>The anonymous product-scan lookup, per client IP.</summary>
    public const string PublicScan = "public-scan";

    /// <summary>The anonymous product-image redirect used by the RFID handheld, per client IP.</summary>
    public const string PublicImage = "public-image";

    /// <summary>AI Studio render-job creation, per tenant.</summary>
    public const string AiGeneration = "ai-generation";

    /// <summary>A signed-in account changing its own password, per user.</summary>
    public const string PasswordChange = "password-change";

    /// <summary>An admin resetting another account's password, per user.</summary>
    public const string PasswordReset = "password-reset";

    /// <summary>A TV opening a pairing code — anonymous, per client network.</summary>
    public const string PriceScreenCode = "price-screen-code";

    /// <summary>A tenant admin typing a TV's code, per user — guessing another tenant's waiting code.</summary>
    public const string PriceScreenClaim = "price-screen-claim";

    /// <summary>A tenant admin saving an integration's credentials (ikas), per tenant.</summary>
    public const string IntegrationCredentials = "integration-credentials";

    /// <summary>A platform admin saving a tenant's third-party credentials (its PayFlex account), per user.</summary>
    public const string PlatformCredentials = "platform-credentials";
}
