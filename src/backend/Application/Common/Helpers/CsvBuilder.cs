using System.Buffers;
using System.Text;

namespace KuyumSmart.Application.Common.Helpers;

/// <summary>
/// Builds RFC 4180–compliant CSV bytes with UTF-8 BOM so Excel opens without encoding issues.
/// </summary>
public static class CsvBuilder
{
    private static readonly SearchValues<char> EscapeChars = SearchValues.Create(",\"\n\r");

    public static byte[] Build<T>(
        IEnumerable<T> items,
        IReadOnlyList<(string Header, Func<T, string?> Value)> columns)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', columns.Select(c => Escape(c.Header))));

        foreach (var item in items)
            sb.AppendLine(string.Join(',', columns.Select(c => Escape(c.Value(item)))));

        // UTF-8 BOM (EF BB BF) tells Excel to decode as UTF-8.
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.AsSpan().IndexOfAny(EscapeChars) >= 0
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
    }
}
