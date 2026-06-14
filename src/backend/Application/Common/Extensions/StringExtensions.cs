namespace KuyumSmart.Application.Common.Extensions;

public static class StringExtensions
{
    /// <summary>Clamps a string to <paramref name="maxLength"/> characters. Returns <see cref="string.Empty"/> for null/empty input.</summary>
    public static string Truncate(this string? value, int maxLength) =>
        string.IsNullOrEmpty(value) ? string.Empty : value[..Math.Min(value.Length, maxLength)];
}
