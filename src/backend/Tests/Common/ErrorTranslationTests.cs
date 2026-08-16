using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Common;

/// <summary>
/// Every error code the Domain can produce must resolve to a real sentence in all three languages.
/// <para>
/// Written after a production defect where a failed AI Studio render put DEVELOPER text on a jeweler's screen.
/// The fix stores the error CODE and resolves it per read, which only holds while every reachable code has a
/// translation — and the failure mode is silent: <c>ILocalizer</c> falls back to <c>DeveloperMessage</c> rather
/// than throwing, so nothing breaks until a user is reading English internals in a Turkish UI.
/// </para>
/// <para>
/// Scoped to the whole Domain, not just AI Studio: when these tests were first written the AI Studio codes were
/// complete but ten others were not (<c>ExchangeRate.Query.*</c>, <c>InventoryStock.Scan.*</c>) — the same latent
/// defect, just in features nobody had hit yet.
/// </para>
/// </summary>
public class ErrorTranslationTests
{
    [Theory]
    [InlineData("tr")]
    [InlineData("en")]
    [InlineData("de")]
    public void EveryDomainErrorCode_HasATranslation(string language)
    {
        var translations = TranslationFiles.Load(language);

        var missing = TranslationFiles
            .AllErrorCodes()
            .Where(entry => !translations.ContainsKey(entry.Code))
            .Select(entry => $"{entry.Code} ({entry.Declarer})")
            .Distinct()
            .Order()
            .ToArray();

        Assert.True(
            missing.Length == 0,
            $"AppTranslations.{language}.json has no entry for: {string.Join(", ", missing)}. "
                + "Without one the user reads the raw English developer message instead of a localized sentence."
        );
    }

    /// <summary>A key added to one language and forgotten in the others is the same defect, just narrower — it
    /// surfaces only for the users who picked that language, which is exactly who is least likely to report it.</summary>
    [Fact]
    public void TheThreeTranslationFiles_DeclareTheSameKeys()
    {
        var byLanguage = TranslationFiles.Languages.ToDictionary(
            language => language,
            language => TranslationFiles.Load(language).Keys.ToHashSet()
        );

        var union = byLanguage.Values.Aggregate(new HashSet<string>(), (all, keys) => [.. all, .. keys]);

        var gaps = byLanguage
            .Select(entry => (Language: entry.Key, Missing: union.Except(entry.Value).Order().ToArray()))
            .Where(entry => entry.Missing.Length > 0)
            .Select(entry => $"{entry.Language} is missing: {string.Join(", ", entry.Missing)}")
            .ToArray();

        Assert.True(gaps.Length == 0, $"Translation files are out of sync — {string.Join(" | ", gaps)}");
    }
}
