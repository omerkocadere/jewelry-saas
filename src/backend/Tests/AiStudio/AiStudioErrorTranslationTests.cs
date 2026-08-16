using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The WORDING of what a jeweler reads when a render fails.
/// <para>
/// That every code has a translation is asserted for the whole Domain in <c>ErrorTranslationTests</c>. This class
/// covers what that test cannot: a translation whose text is just the developer message pasted across would
/// satisfy key-coverage and still reproduce the original defect — a shop owner reading
/// "AiStudio.Provider.AccountUnusable: The image provider account cannot serve requests (no balance, or a
/// revoked/expired key)…" for a fault that was ours, not theirs.
/// </para>
/// </summary>
public class AiStudioErrorTranslationTests
{
    /// <summary>Vocabulary that has no business on a jewellery shop's screen: the vendors we buy capacity from,
    /// an error code echoed back verbatim, and the operational language of our own account.</summary>
    private static readonly string[] Forbidden =
    [
        "kie",
        "fal.ai",
        "fal-ai",
        "nano-banana",
        "AiStudio.",
        "API key",
        "revoked",
        "endpoint",
    ];

    [Theory]
    [InlineData("tr")]
    [InlineData("en")]
    [InlineData("de")]
    public void RenderFailureMessages_ReadAsPlainLanguage(string language)
    {
        var offenders = TranslationFiles
            .Load(language)
            .Where(entry =>
                entry.Key.StartsWith("AiStudio.Render.") || entry.Key.StartsWith("AiStudio.Provider.")
            )
            .SelectMany(entry =>
                Forbidden
                    .Where(word => entry.Value.Contains(word, StringComparison.OrdinalIgnoreCase))
                    .Select(word => $"{entry.Key} contains '{word}'")
            )
            .ToArray();

        Assert.True(offenders.Length == 0, string.Join("; ", offenders));
    }

    /// <summary>Every render-failure message must be a sentence, not a label — the card shows this text alone,
    /// with no other explanation of what happened or what to do next.</summary>
    [Theory]
    [InlineData("tr")]
    [InlineData("en")]
    [InlineData("de")]
    public void RenderFailureMessages_AreWrittenAsSentences(string language)
    {
        var tooTerse = TranslationFiles
            .Load(language)
            .Where(entry =>
                entry.Key.StartsWith("AiStudio.Render.") || entry.Key.StartsWith("AiStudio.Provider.")
            )
            .Where(entry => entry.Value.Length < 30 || !entry.Value.TrimEnd().EndsWith('.'))
            .Select(entry => $"{entry.Key}: \"{entry.Value}\"")
            .ToArray();

        Assert.True(tooTerse.Length == 0, $"Not full sentences — {string.Join("; ", tooTerse)}");
    }
}
