using System.Globalization;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// How a number reads on a label — precision and culture — shared by both renderers.
/// </summary>
/// <remarks>
/// <para>
/// The two label paths, <see cref="LabelDocumentFactory"/> (PDF, QuestPDF) and
/// <see cref="ZplLabelRenderer"/> (ZPL, Zebra), print the same product, and a customer can end up
/// holding both. A gross weight of <c>4.56</c> therefore reads <c>4,56</c> on either one. They still
/// differ on the unit suffix — <c>g</c> on the PDF, <c> gr</c> on the tag — because the PDF sets it
/// at 4pt on a 27 mm face where every character is width the code beside it would rather have.
/// </para>
/// <para>
/// The ZPL path used to format these invariant, on the reasoning that the separator should "stay a
/// dot across every tenant's printer". That argument is really about <b>determinism</b> — not
/// inheriting the server's ambient thread culture — and pinning <see cref="Culture"/> explicitly
/// delivers exactly that, without printing a dot to a Turkish customer while the PDF prints a comma.
/// Nothing technical required the dot either: inside a <c>^FD…^FS</c> block the text is literal
/// data, and a comma is only a delimiter in ZPL <i>command parameters</i>.
/// </para>
/// <para>
/// That exception is real and stays: <c>{PRINT_COUNT}</c> is interpolated into
/// <c>^PQ{PRINT_COUNT},0,0,Y</c>, a command parameter position, so it keeps
/// <see cref="CultureInfo.InvariantCulture"/> — a comma there would break the command, not the
/// typography.
/// </para>
/// </remarks>
internal static class LabelNumberFormats
{
    /// <summary>
    /// The culture every human-readable number on a label is formatted in.
    /// </summary>
    /// <remarks>
    /// Fixed rather than taken from the tenant: labels are printed in-store for a Turkish market and
    /// nothing on the label path carries a locale today. A tenant-chosen culture would belong here,
    /// as one change, rather than at each <c>ToString</c>.
    /// </remarks>
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>
    /// Gross weight — always two decimals, matching the <c>(9,2)</c> column and a jeweller's scale.
    /// </summary>
    public const string Weight = "0.00";

    /// <summary>
    /// Category measurement (ring size, chain length). <c>decimal(5,2)</c> makes a ring size
    /// <c>17.00</c>; <c>0.##</c> drops padding the tag has no room for.
    /// </summary>
    public const string Measurement = "0.##";
}
