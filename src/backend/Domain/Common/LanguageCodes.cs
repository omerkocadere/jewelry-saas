namespace KuyumSmart.Domain.Common;

/// <summary>
/// Supported display language codes (BCP47).
/// Use these constants everywhere a language code string is required
/// to eliminate magic strings and ensure compile-time safety.
/// </summary>
public static class LanguageCodes
{
    /// <summary>Turkish (tr-TR).</summary>
    public const string Turkish = "tr-TR";

    /// <summary>English (en-US).</summary>
    public const string English = "en-US";

    /// <summary>German (de-DE).</summary>
    public const string German = "de-DE";

    /// <summary>
    /// Fallback language used when the user has no saved preference or the
    /// requested language is unsupported. English is the universal SaaS default.
    /// </summary>
    public const string Default = English;

    /// <summary>All supported language codes.</summary>
    public static readonly IReadOnlyList<string> All = [Turkish, English, German];
}
