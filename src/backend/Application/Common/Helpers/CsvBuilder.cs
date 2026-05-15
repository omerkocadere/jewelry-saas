using System.Buffers;
using System.Text;

namespace KuyumSmart.Application.Common.Helpers;

internal sealed class CsvBuilder : IExportBuilder
{
    private static readonly SearchValues<char> EscapeChars = SearchValues.Create(",\"\n\r");

    public byte[] Build<T>(IEnumerable<T> rows, (string Header, Func<T, object?> Selector)[] columns)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(',', columns.Select(c => Escape(c.Header)))).Append("\r\n");

        foreach (var row in rows)
            sb.Append(string.Join(',', columns.Select(c => Escape(c.Selector(row)?.ToString())))).Append("\r\n");

        // UTF-8 BOM (EF BB BF) tells Excel to decode as UTF-8.
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    private static string Escape(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;
        return value.AsSpan().IndexOfAny(EscapeChars) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
