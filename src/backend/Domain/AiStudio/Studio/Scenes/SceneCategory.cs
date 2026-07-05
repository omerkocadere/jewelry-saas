namespace KuyumSmart.Domain.AiStudio.Studio.Scenes;

/// <summary>
/// The gallery shelf a scene tile sits on (playbook §5.5 catalog structure). Purely a browsing axis for the
/// picker's category tabs — the composer never reads it. This is NOT a nested preset group (those were
/// deliberately torn down): tiles stay one flat catalog; the category only filters the view. Values start at 1
/// so an unset 0 can never silently pass as a real category.
/// </summary>
public enum SceneCategory
{
    /// <summary>Studio &amp; colour backdrops — seamless white, gradients, colour blocks, pastels.</summary>
    Studio = 1,

    /// <summary>Premium surfaces — marble, podium, velvet, silk, travertine, mirror acrylic.</summary>
    Premium = 2,

    /// <summary>Natural materials — wood, stone, sand, greenery, flowers, botanicals, water.</summary>
    Natural = 3,

    /// <summary>Human-free context scenes — gift box, vanity, boutique display, deliberate levitation.</summary>
    Context = 4,

    /// <summary>Turkish jewelry sales calendar — Valentine's, winter, Mother's Day, bridal.</summary>
    Seasonal = 5,
}
