namespace KuyumSmart.Domain.OrderTracking;

/// <summary>Text cut to its column — an order's text is the customer's, of any length.</summary>
internal static class OrderText
{
    public static string Fit(string value, int maxLength) => value.Length > maxLength ? value[..maxLength] : value;

    /// <summary>Trimmed and clipped; a blank one is null.</summary>
    public static string? Clean(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Fit(value.Trim(), maxLength);
}
