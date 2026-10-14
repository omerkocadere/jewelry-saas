using System.Net;
using System.Text.RegularExpressions;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>An entry a card matched, and how.</summary>
public sealed record FreezeListHit(FreezeListEntry Entry, FreezeListMatchKind Kind, string EntryFingerprint);

/// <summary>One version of the list, indexed for screening: by Turkish number, and by name for the entries that carry nothing else.</summary>
/// <remarks>
/// <para><b>A number is compared with every entry.</b> TCKN and VKN are unique; a number in the entry is the strongest
/// handle there is.</para>
/// <para><b>A name only with entries that have no number and no birth date.</b> Where the list carries something that
/// tells one person from another, a name alone is somebody else's name (hundreds share one). Where it carries nothing,
/// MASAK's guide says the name is the match. And never a one-word name — the card's "Ahmet" matches nothing.</para>
/// </remarks>
public sealed partial class FreezeListIndex
{
    public static readonly FreezeListIndex Empty = new(null, []);

    private readonly Dictionary<string, List<FreezeListEntry>> _byNumber = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FreezeListEntry>> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _fingerprints = [];
    private readonly Dictionary<string, FreezeListEntry> _byFingerprint = new(StringComparer.Ordinal);
    private readonly List<(FreezeListEntry Entry, string Haystack)> _searchable = [];

    public FreezeListIndex(int? versionId, IEnumerable<FreezeListEntry> entries)
    {
        VersionId = versionId;
        foreach (var entry in entries)
        {
            _fingerprints[entry.SourceNumber] = FreezeListContent.Fingerprint(entry);
            _byFingerprint[_fingerprints[entry.SourceNumber]] = entry;

            foreach (var number in IdentityNumbers.In(entry.IdentityText))
                Add(_byNumber, number, entry);

            if (!entry.HasDistinguishingInfo)
                foreach (var key in NamesOf(entry).Select(NameKeys.Of).Where(IsAFullName).Distinct())
                    Add(_byName, key, entry);

            _searchable.Add(
                (
                    entry,
                    $"{NameKeys.Fold(entry.FullName)} {NameKeys.Fold(entry.OtherNames ?? string.Empty)} {entry.IdentityText}"
                )
            );
        }
    }

    public int? VersionId { get; }

    public int Count => _searchable.Count;

    public IReadOnlyList<FreezeListHit> Match(CardIdentity card)
    {
        // One hit per entry as it reads, the way a review is keyed: two rows MASAK printed alike are one entry, not two
        // reviews of it.
        var hits = new Dictionary<string, FreezeListHit>(StringComparer.Ordinal);

        foreach (var entry in card.Numbers.SelectMany(number => _byNumber.GetValueOrDefault(number) ?? []))
            hits.TryAdd(_fingerprints[entry.SourceNumber], Hit(entry, FreezeListMatchKind.Number));

        if (IsAFullName(card.NameKey))
            foreach (var entry in _byName.GetValueOrDefault(card.NameKey) ?? [])
                hits.TryAdd(_fingerprints[entry.SourceNumber], Hit(entry, FreezeListMatchKind.Name));

        return [.. hits.Values.OrderBy(hit => hit.Entry.SourceNumber)];
    }

    /// <summary>The entry that reads exactly as a review once copied it — null once MASAK has changed it or taken it off.</summary>
    public FreezeListEntry? Find(string entryFingerprint) => _byFingerprint.GetValueOrDefault(entryFingerprint);

    /// <summary>The platform screen's search box: a number, or any part of a name, folded the way <see cref="NameKeys"/> folds.</summary>
    public IReadOnlyList<FreezeListEntry> Search(string term, int limit)
    {
        var folded = NameKeys.Fold(term.Trim());
        return
        [
            .. _searchable
                .Where(row => row.Haystack.Contains(folded, StringComparison.Ordinal))
                .Select(row => row.Entry)
                .OrderBy(entry => entry.SourceNumber)
                .Take(limit),
        ];
    }

    private FreezeListHit Hit(FreezeListEntry entry, FreezeListMatchKind kind) =>
        new(entry, kind, _fingerprints[entry.SourceNumber]);

    private static bool IsAFullName(string key) => key.Contains(' ');

    private static void Add(Dictionary<string, List<FreezeListEntry>> map, string key, FreezeListEntry entry)
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = [];
        list.Add(entry);
    }

    /// <summary>
    /// The entry's name and every other name it is published under, as MASAK writes them: lettered (<c>a) … b) …</c>,
    /// the next letter often glued to the last word), separated by <c>;</c>, a line break or <c> - </c>, and wrapped in
    /// angle brackets. A name written <c>SURNAME, GIVEN</c> is one name — word order does not matter to
    /// <see cref="NameKeys"/> — and a comma may also separate two names, so each piece is offered whole and split.
    /// </summary>
    private static IEnumerable<string> NamesOf(FreezeListEntry entry)
    {
        yield return entry.FullName;

        var written = WebUtility.HtmlDecode(entry.OtherNames ?? string.Empty);
        foreach (var name in OtherNameSeparator().Split(written).Select(piece => piece.Trim(' ', '<', '>')))
        {
            yield return name;
            foreach (var part in name.Split(',', StringSplitOptions.TrimEntries))
                yield return part;
        }
    }

    /// <summary>A semicolon or line break, a spaced hyphen, or a letter-and-bracket marker (<c>a)</c>) — the marker's letter goes with it.</summary>
    [GeneratedRegex(@"[;\r\n]+|\s-\s|\p{L}\)")]
    private static partial Regex OtherNameSeparator();
}
