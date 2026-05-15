using System.Buffers;
using System.Text;

namespace KuyumSmart.Application.Common.Helpers;

internal sealed class CsvBuilder : IExportBuilder
{
    private static readonly SearchValues<char> EscapeChars = SearchValues.Create(",\"\n\r");

    // Spreadsheet applications (Excel, LibreOffice) execute cells starting with these
    // characters as formulas — a CSV injection / formula injection vector (OWASP).
    private static readonly SearchValues<char> FormulaStartChars = SearchValues.Create("=+-@\t|");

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

        // Prefix formula-start characters with an apostrophe so spreadsheets treat
        // the cell as plain text rather than executing it as a formula.
        if (value.AsSpan().IndexOfAny(FormulaStartChars) == 0)
            value = "'" + value;

        // RFC 4180: wrap cells containing delimiter, quote, or line breaks in double
        // quotes and double any embedded quote characters.
        return value.AsSpan().IndexOfAny(EscapeChars) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
