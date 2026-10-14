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
/// Since QuestPDF 2026.9.0 system fonts are off by default and a missing family stops the document
/// instead of being replaced. Labels and demo invoices are set in Arial, which is the host's own font
/// (Arial cannot be redistributed with the app), so system fonts are switched back on here.
/// </para>
/// </remarks>
internal static class QuestPdfRuntime
{
    private static readonly Lock Gate = new();
    private static bool _ready;

    /// <summary>
    /// Sets the licence once per process. Throws if the native libraries cannot be loaded — QuestPDF
    /// remembers that failure for the life of the process, so every later call throws too.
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
            _ready = true;
        }
    }
}
