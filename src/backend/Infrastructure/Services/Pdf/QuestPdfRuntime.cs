using QuestPDF.Drawing;
using QuestPDF.Infrastructure;

namespace KuyumSmart.Infrastructure.Services.Pdf;

/// <summary>
/// Readies QuestPDF — for labels and demo invoices — on first use rather than at startup.
/// </summary>
/// <remarks>
/// Touching <c>QuestPDF.Settings</c> loads QuestPDF's native libraries (<c>QuestPdfSkia.dll</c>,
/// <c>qpdf.dll</c>). Setting the licence while the services were registered therefore meant a deploy
/// that arrived without them failed every request — POS, stock and sales — over a label printer.
/// Here the same failure surfaces only where a PDF is asked for, is logged with QuestPDF's own
/// diagnosis, and shows on <c>/healthz</c> through <see cref="QuestPdfHealthCheck"/>.
/// <para>
/// Since QuestPDF 2026.9.0 a missing font family stops the document instead of being replaced, and
/// Arial is on a Windows server and on no Linux one — so the typeface ships inside this assembly
/// (<c>Services/Pdf/Fonts</c>, SIL OFL, licence beside it) and every label and invoice is laid out the
/// same on every host. Liberation Sans has Arial's exact advance widths and line metrics, so what was
/// laid out for Arial does not move.
/// </para>
/// <para>
/// System fonts stay on, but only as the glyph fallback. The typeface has no Arabic and no emoji, and a
/// buyer's name on an online order can carry either: a host with fonts for them draws the name, as it did
/// when Arial was the typeface; a host with none — a bare Linux container — refuses that PDF, because
/// QuestPDF stops on a glyph nothing can draw. Never the other way round: the typeface itself is never
/// read from the host.
/// </para>
/// </remarks>
internal static class QuestPdfRuntime
{
    /// <summary>The family every label and invoice is set in — the one registered here, never the host's.</summary>
    public const string Typeface = "Liberation Sans";

    private static readonly string[] FontResources =
    [
        $"{typeof(QuestPdfRuntime).Namespace}.Fonts.LiberationSans-Regular.ttf",
        $"{typeof(QuestPdfRuntime).Namespace}.Fonts.LiberationSans-Bold.ttf",
    ];

    private static readonly Lock Gate = new();
    private static bool _ready;

    /// <summary>
    /// Sets the licence and registers the typeface, once per process. Throws if the native libraries
    /// cannot be loaded — QuestPDF remembers that failure for the life of the process, so every later
    /// call throws too — or if the embedded typeface is missing from the assembly.
    /// </summary>
    public static void EnsureReady()
    {
        if (_ready)
            return;

        lock (Gate)
        {
            if (_ready)
                return;

            QuestPDF.Settings.License = LicenseType.Community;
            QuestPDF.Settings.UseSystemFonts = true;

            foreach (var resource in FontResources)
                FontManager.RegisterFontFromEmbeddedResource(typeof(QuestPdfRuntime).Assembly, resource);

            _ready = true;
        }
    }
}
