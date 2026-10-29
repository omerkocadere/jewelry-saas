namespace KuyumSmart.Domain.OrderTracking;

/// <summary>Text cut to its column — an order's text is the customer's, of any length.</summary>
public static class OrderText
{
    public static string Fit(string value, int maxLength) => value.Length > maxLength ? value[..maxLength] : value;

    /// <summary>Trimmed and clipped; a blank one is null.</summary>
    public static string? Clean(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Fit(value.Trim(), maxLength);

    /// <summary>
    /// A chosen value in its one spelling: every run of spaces, tabs and line breaks one space, trimmed and clipped; a
    /// blank one is null. ikas's "BÜYÜK  KALP" and "BÜYÜK KALP" are one figure, on a piece and in the catalogue alike.
    /// </summary>
    public static string? Choice(string? value, int maxLength)
    {
        // No separator splits on every character char.IsWhiteSpace calls one.
        var words = value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        return words.Length == 0 ? null : Fit(string.Join(' ', words), maxLength);
    }
}
