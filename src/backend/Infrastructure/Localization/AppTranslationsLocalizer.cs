using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;

namespace KuyumSmart.Infrastructure.Localization;

/// <summary>
/// The app's translations — <c>Resources/Localization/AppTranslations.{language}.json</c> under the content root — looked
/// up by <see cref="CultureInfo.CurrentUICulture"/>, then its parents: tr-TR reads tr.
/// </summary>
/// <remarks>
/// <para><b>Every language is read once, when the app starts</b>, into a frozen table: no request loads anything, so a
/// language's first requests cannot race its load. The JSON library this replaces marked a file loaded before reading it
/// and remembered every key missed meanwhile as missing for good — a page firing its first requests at once left their
/// validators' field names untranslated until a restart.</para>
/// <para>A key no language has, or a culture none is shipped for, gets the key back marked not found — never an error.</para>
/// </remarks>
internal sealed class AppTranslationsLocalizer : IStringLocalizer<AppTranslations>
{
    private readonly FrozenDictionary<string, FrozenDictionary<string, string>> _languages;
    private readonly string _folder;

    public AppTranslationsLocalizer(IHostEnvironment environment)
    {
        _folder = Path.Combine(environment.ContentRootPath, "Resources", "Localization");
        var files = Directory.Exists(_folder) ? Directory.GetFiles(_folder, $"{nameof(AppTranslations)}.*.json") : [];
        if (files.Length == 0)
            throw new InvalidOperationException($"No {nameof(AppTranslations)}.*.json under '{_folder}'.");

        _languages = files.ToFrozenDictionary(
            file => Path.GetFileNameWithoutExtension(file)[(nameof(AppTranslations).Length + 1)..],
            file => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!.ToFrozenDictionary(),
            StringComparer.OrdinalIgnoreCase
        );
    }

    public LocalizedString this[string name]
    {
        get
        {
            var value = Find(name);
            return new LocalizedString(name, value ?? name, resourceNotFound: value is null, _folder);
        }
    }

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var value = Find(name);
            return new LocalizedString(
                name,
                string.Format(CultureInfo.CurrentCulture, value ?? name, arguments),
                resourceNotFound: value is null,
                _folder
            );
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in Tables(CultureInfo.CurrentUICulture, includeParentCultures))
        {
            foreach (var (name, value) in table)
            {
                if (seen.Add(name))
                    yield return new LocalizedString(name, value, resourceNotFound: false, _folder);
            }
        }
    }

    private string? Find(string name)
    {
        foreach (var table in Tables(CultureInfo.CurrentUICulture, includeParents: true))
        {
            if (table.TryGetValue(name, out var value))
                return value;
        }

        return null;
    }

    /// <summary>The culture's own table, then — when asked — its parents', down to the invariant culture, which has none.</summary>
    private IEnumerable<FrozenDictionary<string, string>> Tables(CultureInfo culture, bool includeParents)
    {
        for (var current = culture; current.Name.Length > 0; current = current.Parent)
        {
            if (_languages.TryGetValue(current.Name, out var table))
                yield return table;
            if (!includeParents)
                yield break;
        }
    }
}
