namespace KuyumSmart.Application.Common.Options;

/// <summary>
/// Who may feed the platform-wide inspiration gallery (user decision, 2026-08-17).
///
/// <para><b>Why this exists.</b> A gallery tile now carries the SOURCE photograph next to the render, because a
/// jeweler judging "can I get this look" needs to see what it started from. That photograph is a raw, unstyled
/// product shot — it can hold a shop counter, neighbouring stock, a hand, a price tag — and the gallery is one
/// shared catalog every tenant browses. Publishing another jeweler's raw file to their competitors is not a
/// thing a curator should be able to do by clicking the wrong row.</para>
///
/// <para>So the gallery is narrowed to a single SHOWCASE tenant: the platform's own. Every promotable asset then
/// belongs to us by construction, the source photo is ours to publish, and the isolation question is answered by
/// arithmetic instead of by the curator remembering whose image they are looking at.</para>
///
/// <para><b>Null fails closed.</b> An unconfigured deployment cannot promote anything. The alternative — treating
/// "unset" as "anyone" — would make a forgotten config line the one path that publishes a stranger's photograph,
/// which is exactly the failure this option exists to remove.</para>
///
/// Lives in Application, not the Infrastructure <c>AiStudioOptions</c> tree, because the promote handler consumes
/// it and Application cannot reference Infrastructure — same reason as <see cref="AiStudioRenderOptions"/>.
/// </summary>
public sealed class AiStudioInspirationOptions
{
    public const string SectionName = "AiStudio:Inspirations";

    /// <summary>The only tenant whose renders may be promoted into the gallery. Null blocks promotion entirely.
    /// <para>Deliberately NOT a list. A second showcase tenant would mean two sets of source photos published
    /// under one rule, and nothing in the gallery distinguishes them — if that day comes, the honest change is a
    /// per-row curator decision, not a longer list.</para></summary>
    public int? ShowcaseTenantId { get; init; }
}
