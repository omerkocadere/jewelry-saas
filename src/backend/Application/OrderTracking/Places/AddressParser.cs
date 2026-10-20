using System.Text;
using System.Text.RegularExpressions;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Places;

/// <summary>What the parser could not settle, for the form to point at.</summary>
public enum AddressWarning
{
    NameMissing = 1,
    PhoneMissing = 2,
    CityMissing = 3,

    /// <summary>The district named is in several provinces ("Merkez") and none was written — pick one.</summary>
    CityAmbiguous = 4,
    DistrictMissing = 5,
}

/// <summary>A pasted message, split into the order's fields — each one a suggestion the form shows for checking.</summary>
/// <param name="CityCandidates">The provinces the district could belong to, when the province was not written.</param>
public sealed record ParsedAddress(
    string? Name,
    string? Phone,
    string? City,
    string? District,
    string? AddressLine,
    IReadOnlyList<string> CityCandidates,
    IReadOnlyList<AddressWarning> Warnings
);

/// <summary>
/// Splits a customer's WhatsApp message into name, phone, province, district and address — on this server, from a
/// fixed list (<see cref="TurkeyPlaces"/>), with no outside service: the message never leaves the shop's own system.
/// </summary>
/// <remarks>
/// <para>Customers write addresses every way: "Merkez mah. Fırın sk. no 5 Avcılar İstanbul", province first or last or
/// not at all, everything in one line with the phone in the middle. What the parser holds on to:</para>
/// <list type="bullet">
/// <item>A Turkish mobile number, however it is spaced, is the phone — written back in E.164, +90XXXXXXXXXX.</item>
/// <item>A province is a province only if it is one of the 81; a district only if it belongs to that province. A
/// district named without its province gives the province when only one has it ("Avcılar" → İstanbul) and the
/// candidates when several do ("Merkez").</item>
/// <item>A word followed by "mahallesi"/"mah." is a neighbourhood, never the district: "Yenimahalle" is a district in
/// Ankara and a neighbourhood in a hundred towns.</item>
/// <item>The name is the first line with only words in it — no digits, no street words, no place.</item>
/// </list>
/// <para>Every field it fills is a suggestion: the form shows them and the person entering the order checks them.</para>
/// </remarks>
public static partial class AddressParser
{
    /// <summary>The longest place name, in words ("Kahramanmaraş" is one, "19 Mayıs" two).</summary>
    private const int MaxPlaceWords = 3;

    private static readonly HashSet<string> NeighbourhoodWords = ["mah", "mahalle", "mahallesi", "mh"];

    private static readonly HashSet<string> StreetWords =
    [
        "mah",
        "mahalle",
        "mahallesi",
        "mh",
        "sok",
        "sk",
        "sokak",
        "sokagi",
        "cad",
        "cd",
        "cadde",
        "caddesi",
        "bulvar",
        "bulvari",
        "blv",
        "no",
        "numara",
        "apt",
        "apartmani",
        "daire",
        "kat",
        "blok",
        "site",
        "sitesi",
        "koy",
        "koyu",
        "mevkii",
        "adres",
        "adresi",
    ];

    /// <summary>"Ad Soyad:", "Tel:", "Adres:" — labels people put before what they write.</summary>
    private static readonly string[] Labels =
    [
        "ad soyad",
        "adsoyad",
        "ad-soyad",
        "isim soyisim",
        "isim",
        "alici",
        "alıcı",
        "telefon",
        "tel",
        "cep",
        "adres",
        "il",
        "ilce",
        "ilçe",
    ];

    public static ParsedAddress Parse(string text)
    {
        var warnings = new List<AddressWarning>();
        var phoneMatch = PhonePattern().Match(text);
        var phone = phoneMatch.Success ? NormalizePhone(phoneMatch.Value) : null;
        var rest = phoneMatch.Success
            ? text.Remove(phoneMatch.Index, phoneMatch.Length).Insert(phoneMatch.Index, "\n")
            : text;

        var lines = rest.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(StripLabel)
            .Where(l => l.Length > 0)
            .ToList();

        var words = WordPattern()
            .Matches(string.Join('\n', lines))
            .Select(m => (m.Index, m.Length, Key: OrderSearchText.Compact(m.Value)))
            .ToList();
        var joined = string.Join('\n', lines);

        // Every run of up to three words that names a province, or a district, with where it stands.
        var cityHits = new List<(int Start, int End, string City)>();
        var districtHits = new List<(int Start, int End, string Key, int WordIndex)>();
        for (var i = 0; i < words.Count; i++)
        {
            var run = new StringBuilder();
            for (var n = 1; n <= MaxPlaceWords && i + n <= words.Count; n++)
            {
                var key = run.Append(words[i + n - 1].Key).ToString();
                var start = words[i].Index;
                var end = words[i + n - 1].Index + words[i + n - 1].Length;
                if (TurkeyPlaces.FindCity(key) is { } named)
                    cityHits.Add((start, end, named));
                if (TurkeyPlaces.CitiesWithDistrict(key).Count > 0 && !IsNeighbourhood(words, i + n))
                    districtHits.Add((start, end, key, i));
            }
        }

        // The province written last wins: an address ends "Avcılar / İstanbul".
        var cityHit = cityHits.Count > 0 ? cityHits[^1] : default;
        var city = cityHits.Count > 0 ? cityHit.City : null;
        (int Start, int End, string Key, int WordIndex) districtHit = default;
        string? district = null;
        IReadOnlyList<string> candidates = [];

        if (city is not null)
        {
            var inCity = districtHits
                .Where(h => TurkeyPlaces.FindDistrict(city, h.Key) is not null && !Overlaps(h, cityHit))
                .ToList();
            if (inCity.Count > 0)
            {
                districtHit = inCity[^1];
                district = TurkeyPlaces.FindDistrict(city, districtHit.Key);
            }
        }
        else if (districtHits.Count > 0)
        {
            districtHit = districtHits[^1];
            candidates = TurkeyPlaces.CitiesWithDistrict(districtHit.Key);
            if (candidates.Count == 1)
            {
                city = candidates[0];
                district = TurkeyPlaces.FindDistrict(city, districtHit.Key);
                candidates = [];
            }
            else
            {
                // The same name in every candidate: the district is known, its province is to be picked.
                district = TurkeyPlaces.FindDistrict(candidates[0], districtHit.Key);
                warnings.Add(AddressWarning.CityAmbiguous);
            }
        }

        // The name: the first line of words alone, before anything else is taken from the text.
        var name = lines.FirstOrDefault(IsNameLine);

        // The address: everything else, with the phone, the name and the places taken out.
        var spans = new List<(int Start, int End)>();
        if (city is not null && cityHits.Count > 0)
            spans.Add((cityHit.Start, cityHit.End));
        if (district is not null)
            spans.Add((districtHit.Start, districtHit.End));
        var address = joined;
        foreach (var (start, end) in spans.OrderByDescending(s => s.Start))
            address = address.Remove(start, end - start);
        var addressLines = address
            .Split('\n')
            .Select(l => SeparatorRun().Replace(l, " ").Trim(' ', '/', '-', ',', '.', ';', ':'))
            .Where(l => l.Length > 0 && l != name)
            .ToList();
        var addressLine = addressLines.Count > 0 ? string.Join(", ", addressLines) : null;

        if (name is null)
            warnings.Add(AddressWarning.NameMissing);
        if (phone is null)
            warnings.Add(AddressWarning.PhoneMissing);
        if (city is null && candidates.Count == 0)
            warnings.Add(AddressWarning.CityMissing);
        if (city is not null && district is null)
            warnings.Add(AddressWarning.DistrictMissing);

        return new ParsedAddress(name, phone, city, district, addressLine, candidates, warnings);
    }

    /// <summary>
    /// A Turkish number, mobile or landline, in E.164 — <c>+905321112233</c>, the way the app stores every phone
    /// and the screens format it. Null when it is not ten digits after the country code or the trunk zero.
    /// </summary>
    public static string? NormalizePhone(string? value)
    {
        var digits = value.DigitsOnly();
        if (digits.StartsWith("90", StringComparison.Ordinal) && digits.Length == 12)
            digits = digits[2..];
        if (digits.StartsWith('0') && digits.Length == 11)
            digits = digits[1..];
        return digits.Length == 10 && digits[0] != '0' ? "+90" + digits : null;
    }

    private static bool IsNeighbourhood(List<(int Index, int Length, string Key)> words, int next) =>
        next < words.Count && NeighbourhoodWords.Contains(words[next].Key);

    private static bool Overlaps(
        (int Start, int End, string Key, int WordIndex) hit,
        (int Start, int End, string City) city
    ) => hit.Start < city.End && city.Start < hit.End;

    private static bool IsNameLine(string line)
    {
        if (line.Any(char.IsDigit))
            return false;
        var words = WordPattern().Matches(line).Select(m => OrderSearchText.Compact(m.Value)).ToList();
        if (words.Count is < 2 or > 4)
            return false;
        if (words.Any(StreetWords.Contains))
            return false;
        // A line that is only a place ("Avcılar İstanbul") is not a person.
        return words.Any(w => TurkeyPlaces.FindCity(w) is null && TurkeyPlaces.CitiesWithDistrict(w).Count == 0);
    }

    private static string StripLabel(string line)
    {
        var folded = line.TrimStart();
        foreach (var label in Labels)
        {
            if (
                folded.Length > label.Length
                && folded.StartsWith(label, StringComparison.OrdinalIgnoreCase)
                && folded[label.Length] is ':' or '-' or '='
            )
                return folded[(label.Length + 1)..].Trim();
        }
        return line.Trim();
    }

    [GeneratedRegex(@"(?:\+?\s*9\s*0[\s\-.]*)?\(?0?\s*5\d{2}\)?[\s\-.]*\d{3}[\s\-.]*\d{2}[\s\-.]*\d{2}")]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex SeparatorRun();
}
