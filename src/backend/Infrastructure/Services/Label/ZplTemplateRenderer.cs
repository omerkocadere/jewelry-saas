using System.Text;

namespace KuyumSmart.Infrastructure.Services.Label;

/// <summary>
/// Minimal <c>{KEY}</c>-style substitution for ZPL templates. Unknown
/// placeholders are replaced with the empty string. Values are scrubbed of
/// ZPL control characters (<c>^</c> and <c>~</c>) so tenant/product strings
/// cannot break out of their field.
/// </summary>
internal static class ZplTemplateRenderer
{
    public static string Render(string template, IReadOnlyDictionary<string, string> vars)
    {
        var sb = new StringBuilder(template.Length);
        var i = 0;
        while (i < template.Length)
        {
            if (template[i] == '{')
            {
                var end = template.IndexOf('}', i + 1);
                if (end > i)
                {
                    var key = template.Substring(i + 1, end - i - 1);
                    sb.Append(vars.TryGetValue(key, out var value) ? Sanitize(value) : string.Empty);
                    i = end + 1;
                    continue;
                }
            }

            sb.Append(template[i]);
            i++;
        }

        return sb.ToString();
    }

    private static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        // ZPL command introducers — replace to keep field contents inert.
        return value.Replace('^', ' ').Replace('~', ' ');
    }
}
