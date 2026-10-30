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

    /// <summary>Two districts of the province are written ("Seyhan" and "Çukurova") — pick one; none is guessed.</summary>
    DistrictAmbiguous = 6,

    /// <summary>Two different numbers are written and nothing says which is the customer's — pick one.</summary>
    PhoneAmbiguous = 7,
}

/// <summary>
/// A pasted message, split into the order's fields — each one a suggestion the form shows for checking. Where the message
/// itself holds two answers, the field stays empty and the answers come as candidates: a wrong district or number
/// filled in is worse than an empty one, which the person entering the order sees.
/// </summary>
/// <param name="CityCandidates">The provinces the district could belong to, when the province was not written.</param>
/// <param name="DistrictCandidates">The province's districts the message names, when it names more than one.</param>
/// <param name="PhoneCandidates">The numbers the message holds, when it holds more than one and none is marked.</param>
public sealed record ParsedAddress(
    string? Name,
    string? Phone,
    string? City,
    string? District,
    string? AddressLine,
    IReadOnlyList<string> CityCandidates,
    IReadOnlyList<string> DistrictCandidates,
    IReadOnlyList<string> PhoneCandidates,
    IReadOnlyList<AddressWarning> Warnings
);

/// <summary>
/// Splits a customer's WhatsApp message into name, phone, province, district and address — on this server, from a
/// fixed list (<see cref="TurkeyPlaces"/>), with no outside service: the message never leaves the tenant's own system.
/// </summary>
/// <remarks>
/// <para>Customers write addresses every way: on lines or on one line cut by commas or dashes, with labels ("Ad Soyad :",
/// "Tel:", "İl/İlçe:") or without, province first or last or not at all, in capitals or without Turkish letters, with a
/// "Merhaba" above and a "Kapıda ödeme" below. What the parser holds on to:</para>
/// <list type="bullet">
/// <item>A Turkish number, however it is spaced, is the phone — written back in E.164, +90XXXXXXXXXX.</item>
/// <item>A label decides what follows it, wherever it stands in the line and however it is spelled.</item>
/// <item>A province is a province only if it is one of the 81; a district only if it belongs to that province. Where the
/// message names several provinces, the one with its district in the message wins; a district named without its
/// province gives the province when only one has it ("Avcılar" → İstanbul) and the candidates when several do.</item>
/// <item>A place name followed by a street word is a street, not where the parcel goes: "İstanbul Caddesi", "Bursa
/// Yolu", "Yenimahalle Mah." — a district in Ankara and a neighbourhood in a hundred towns.</item>
/// <item>The name is the first piece of only words — no digits, no street words, no place, no greeting.</item>
/// <item>Greetings and payment lines ("Merhaba", "Kapıda ödeme", "Teşekkürler") are nobody's address.</item>
/// </list>
/// <para>Every field it fills is a suggestion: the form shows them and the person entering the order checks them.
/// Measured against the test tenant's web orders written out in sixteen message shapes before any change here.</para>
/// </remarks>
public static partial class AddressParser
{
    /// <summary>The longest place name, in words ("Kahramanmaraş" is one, "19 Mayıs" two).</summary>
    private const int MaxPlaceWords = 3;

    /// <summary>The longest label, in words ("Alıcı Adı Soyadı").</summary>
    private const int MaxLabelWords = 3;

    /// <summary>After a place name, these make it a street, a neighbourhood or a building instead.</summary>
    private static readonly HashSet<string> MakesItAStreet =
    [
        "mah",
        "mahalle",
        "mahallesi",
        "mahalesi",
        "mahlesi",
        "mahhallesi",
        "mh",
        "cad",
        "cd",
        "cadde",
        "caddesi",
        "sok",
        "sk",
        "sokak",
        "sokagi",
        "bulvar",
        "bulvari",
        "blv",
        "yolu",
        "asfalti",
        "cikmazi",
        "meydani",
        "apt",
        "apartmani",
        "site",
        "sitesi",
        "plaza",
        "avm",
        "koyu",
    ];

    /// <summary>Words a person's name never holds.</summary>
    private static readonly HashSet<string> StreetWords =
    [
        .. MakesItAStreet,
        "no",
        "numara",
        "daire",
        "kat",
        "blok",
        "koy",
        "mevkii",
        "adres",
        "adresi",
    ];

    /// <summary>A piece made of these alone is a greeting or a payment note, not part of the address.</summary>
    private static readonly HashSet<string> SmallTalk =
    [
        "merhaba",
        "merhabalar",
        "mrb",
        "selam",
        "selamlar",
        "slm",
        "iyi",
        "gunler",
        "aksamlar",
        "calismalar",
        "kolay",
        "gelsin",
        "tesekkurler",
        "tesekkur",
        "ederim",
        "ederiz",
        "tsk",
        "tskler",
        "sagolun",
        "sagol",
        "saygilar",
        "saygilarimla",
        "kapida",
        "odeme",
        "odemeli",
        "nakit",
        "kart",
        "kredi",
        "karti",
        "kartiyla",
        "kartla",
        "ile",
        "havale",
        "eft",
        "olacak",
        "olsun",
        "siparis",
        "siparisim",
        "lutfen",
        "rica",
    ];

    private enum Field
    {
        Name,
        Phone,
        Address,
        City,
        District,
        Place,
    }

    /// <summary>"Ad Soyad:", "Tel No :", "İl/İlçe:" — what people put before what they write, by its folded key.</summary>
    private static readonly Dictionary<string, Field> Labels = new()
    {
        ["adsoyad"] = Field.Name,
        ["adsoyadi"] = Field.Name,
        ["adisoyadi"] = Field.Name,
        ["adisoyad"] = Field.Name,
        ["isim"] = Field.Name,
        ["isimsoyisim"] = Field.Name,
        ["isimsoyad"] = Field.Name,
        ["alici"] = Field.Name,
        ["aliciadi"] = Field.Name,
        ["aliciadisoyadi"] = Field.Name,
        ["musteri"] = Field.Name,
        ["musteriadi"] = Field.Name,
        ["telefon"] = Field.Phone,
        ["telefonno"] = Field.Phone,
        ["telefonnumarasi"] = Field.Phone,
        ["tel"] = Field.Phone,
        ["telno"] = Field.Phone,
        ["cep"] = Field.Phone,
        ["ceptel"] = Field.Phone,
        ["ceptelefonu"] = Field.Phone,
        ["gsm"] = Field.Phone,
        ["iletisim"] = Field.Phone,
        ["adres"] = Field.Address,
        ["adresi"] = Field.Address,
        ["adresim"] = Field.Address,
        ["acikadres"] = Field.Address,
        ["adresbilgisi"] = Field.Address,
        ["adresbilgileri"] = Field.Address,
        ["teslimatadresi"] = Field.Address,
        ["tamadres"] = Field.Address,
        ["il"] = Field.City,
        ["sehir"] = Field.City,
        ["ilce"] = Field.District,
        ["ililce"] = Field.Place,
        ["ilceil"] = Field.Place,
    };

    /// <summary>
    /// Labels that stand for themselves even without a colon — "Adres Konuk sever mah…", "Alıcı Elif Deveci" — because no
    /// address or name starts with them. "İl" and "İlçe" are not among them: without a colon they are just words.
    /// </summary>
    private static readonly HashSet<string> BareLabels =
    [
        "adsoyad",
        "adisoyadi",
        "isimsoyisim",
        "alici",
        "aliciadi",
        "aliciadisoyadi",
        "telefon",
        "tel",
        "telno",
        "cep",
        "ceptel",
        "gsm",
        "adres",
        "acikadres",
        "adresbilgisi",
        "teslimatadresi",
    ];

    /// <summary>A piece holding one of these names a place of business or a landmark, never a person.</summary>
    private static readonly HashSet<string> NotAPerson =
    [
        "sube",
        "subesi",
        "depo",
        "deposu",
        "kargo",
        "is",
        "yeri",
        "isyeri",
        "teslim",
        "eczane",
        "eczanesi",
        "hastane",
        "hastanesi",
        "okul",
        "okulu",
        "otel",
        "oteli",
        "magaza",
        "magazasi",
        "fabrika",
        "fabrikasi",
        "ofis",
        "ofisi",
        "sirket",
        "sirketi",
        "kasaba",
        "kasabasi",
        "belde",
        "beldesi",
        "karsisi",
        "yani",
        "arkasi",
        "cami",
        "camii",
        "parki",
        "carsi",
        "carsisi",
        "merkezi",
        "residence",
        "rezidans",
        "konutlari",
        "evleri",
        "lojman",
        "lojmanlari",
        "universite",
        "universitesi",
        "fakulte",
        "fakultesi",
        "kampus",
        "kampusu",
        "cafe",
        "kafe",
        "restoran",
        "restaurant",
        "market",
        "marketi",
        "kuafor",
        "berber",
        "bufe",
        "dukkan",
        "dukkani",
        "atolye",
        "atolyesi",
        "bahcesi",
        "salonu",
    ];

    /// <summary>One piece of the message: what a label said it is (if one did), its text, and the line it came from.</summary>
    private sealed record Piece(Field? Label, string Text, int Line, bool LeadsLine);

    /// <summary>A word of a piece: where it stands in the piece, and its folded key.</summary>
    private readonly record struct Word(int Piece, int InPiece, int Start, int End, string Key);

    /// <summary>A run of words naming a province or a district: its words, by their place among all the words.</summary>
    private readonly record struct Hit(int First, int Count, string Key, bool Edge);

    public static ParsedAddress Parse(string text)
    {
        var warnings = new List<AddressWarning>();
        // WhatsApp copies a number with no-break spaces between its digits and direction marks around it. Read as they
        // are, the number is not one and lands in the address.
        text = InvisibleMark().Replace(SpaceSeparator().Replace(text, " "), "");
        text = text.Replace("\r", "").Replace('\t', ' ');
        var oneLine = !text.Trim().Contains('\n');

        var (phone, phoneLine, phoneCandidates) = TakePhones(ref text);
        // A name label followed by what no name holds ("Alıcı Elif Deveci CEP … adres …") labels nothing: the piece goes on
        // as an unlabelled one.
        var pieces = Pieces(text)
            .Select(p => p.Label == Field.Name && !IsLabelledName(p.Text) ? p with { Label = null } : p)
            .ToList();

        // A label's own word is the strongest hint there is: what follows "Ad Soyad:" is the name.
        var name = pieces.FirstOrDefault(p => p.Label == Field.Name)?.Text;
        if (phoneCandidates.Count == 0)
            phone ??= pieces
                .Where(p => p.Label == Field.Phone)
                .Select(p => NormalizePhone(p.Text))
                .FirstOrDefault(p => p is not null);

        // Otherwise a line of words alone, nearest the phone first — the name stands just above or below the number. The
        // lead of a line cut by commas only when the whole message is one line, and only as two words: on a line of its
        // own it is the address, and a third word may already be the neighbourhood ("Büşra Çan Işıklar, belen sk.").
        if (name is null)
        {
            var candidates = pieces
                .Where(p =>
                    p.Label is null
                    && IsName(p.Text)
                    && (IsWholeLine(pieces, p) || oneLine && p.LeadsLine && Words(p.Text).Count == 2)
                )
                .ToList();
            name = (
                candidates.FirstOrDefault(p => phoneLine is { } at && p.Line >= at - 1 && p.Line <= at + 2)
                ?? candidates.FirstOrDefault()
            )?.Text;
        }
        name = name is null ? null : Once(name);

        // What is left is where the parcel goes: the address, the province and the district in some order.
        var rest = pieces
            .Where(p => p.Label is not (Field.Name or Field.Phone))
            .Where(p => !(p.Label is null && p.Text == name))
            .ToList();
        var (city, district, cityCandidates, districtCandidates, used) = Places(rest);

        var addressParts = new List<string>();
        for (var i = 0; i < rest.Count; i++)
        {
            var spots = used.Where(u => u.Piece == i).ToList();
            // A piece a label gave to the province or the district is spent once read.
            if (rest[i].Label is Field.City or Field.District or Field.Place && spots.Count > 0)
                continue;
            var cleaned = Clean(Remove(rest[i].Text, spots));
            if (cleaned.Length > 0)
                addressParts.Add(cleaned);
        }
        var addressLine = addressParts.Count > 0 ? string.Join(", ", addressParts) : null;

        if (name is null)
            warnings.Add(AddressWarning.NameMissing);
        if (phoneCandidates.Count > 0)
            warnings.Add(AddressWarning.PhoneAmbiguous);
        else if (phone is null)
            warnings.Add(AddressWarning.PhoneMissing);
        if (city is null && cityCandidates.Count == 0)
            warnings.Add(AddressWarning.CityMissing);
        if (cityCandidates.Count > 0)
            warnings.Add(AddressWarning.CityAmbiguous);
        if (districtCandidates.Count > 0)
            warnings.Add(AddressWarning.DistrictAmbiguous);
        else if (city is not null && district is null)
            warnings.Add(AddressWarning.DistrictMissing);

        return new ParsedAddress(
            name,
            phone,
            city,
            district,
            addressLine,
            cityCandidates,
            districtCandidates,
            phoneCandidates,
            warnings
        );
    }

    /// <summary>
    /// A Turkish number, mobile or landline, in E.164 — <c>+905321112233</c>, the way the app stores every phone
    /// and the screens format it. Null when it is not ten digits after the country code or the trunk zero, or when
    /// it does not start the way a Turkish number does (2–4 a landline, 5 a mobile, 8 a business line).
    /// </summary>
    public static string? NormalizePhone(string? value)
    {
        var digits = value.DigitsOnly();
        if (digits.StartsWith("90", StringComparison.Ordinal) && digits.Length == 12)
            digits = digits[2..];
        if (digits.StartsWith('0') && digits.Length == 11)
            digits = digits[1..];
        return digits.Length == 10 && digits[0] is >= '2' and <= '5' or '8' ? "+90" + digits : null;
    }

    /// <summary>
    /// The customer's number, and every number taken out of the text with it — and the line it stood on, where the name
    /// is looked for next. The same number written twice is one. Two different ones are not chosen between, unless a
    /// label marks one ("Tel: …"): a number written into the address may be a tenant's, or the sender's.
    /// </summary>
    private static (string? Phone, int? Line, IReadOnlyList<string> Candidates) TakePhones(ref string text)
    {
        var matches = MobilePattern().Matches(text) is { Count: > 0 } mobiles
            ? mobiles
            : LandlinePattern().Matches(text);
        var found = matches
            .Select(m => (Match: m, Number: NormalizePhone(m.Value)))
            .Where(f => f.Number is not null)
            .ToList();
        if (found.Count == 0)
            return (null, null, []);

        var source = text;
        var numbers = found.Select(f => f.Number!).Distinct().ToList();
        var marked = found.Where(f => FollowsPhoneLabel(source, f.Match)).Select(f => f.Number!).Distinct().ToList();
        var phone = numbers.Count == 1 ? numbers[0] : null;
        phone ??= marked.Count == 1 ? marked[0] : null;

        var at = found.First(f => phone is null || f.Number == phone).Match;
        var line = text[..at.Index].Count(c => c == '\n');

        // The customer's number leaves the text wherever it stands. Any other leaves it only from a line of its own:
        // written into the address ("annemin tel 0555 …") it stays there, for the person to read what it is.
        foreach (var (match, number) in Enumerable.Reverse(found))
        {
            if (number == phone || StandsAlone(source, match))
                text = text.Remove(match.Index, match.Length).Insert(match.Index, "\n");
        }
        return (phone, line, phone is null ? numbers : []);
    }

    /// <summary>Whether the number is all its line holds, but for a phone label before it.</summary>
    private static bool StandsAlone(string text, Match number)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(number.Index - 1, 0)) + 1;
        var lineEnd = text.IndexOf('\n', number.Index + number.Length) is var end and >= 0 ? end : text.Length;
        var before = Words(text[lineStart..number.Index]);
        var after = Words(text[(number.Index + number.Length)..lineEnd]);
        return after.Count == 0
            && (before.Count == 0 || Labels.GetValueOrDefault(string.Concat(before), Field.Name) == Field.Phone);
    }

    /// <summary>
    /// Whether the number follows a phone label that opens its line or its piece — "Tel: …", "…, Cep 0532 …". A "tel"
    /// inside a sentence marks nothing: in "annemin tel 0555 …" it is someone else's number.
    /// </summary>
    private static bool FollowsPhoneLabel(string text, Match number)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(number.Index - 1, 0)) + 1;
        var line = text[lineStart..number.Index];
        var before = WordPattern().Matches(line).TakeLast(MaxLabelWords).ToList();
        for (var take = 1; take <= before.Count; take++)
        {
            var key = OrderSearchText.Compact(string.Concat(before[^take..].Select(w => w.Value)));
            var opensPiece =
                line[..before[^take].Index].TrimEnd() is var lead
                && (lead.Length == 0 || lead[^1] is ',' or ';' or '|' or '-');
            if (Labels.GetValueOrDefault(key, Field.Name) == Field.Phone && opensPiece)
                return true;
        }
        return false;
    }

    /// <summary>
    /// The message cut into pieces: at line breaks, at labels wherever they stand, and — where no label says otherwise —
    /// at commas, semicolons and spaced dashes, the separators of a message typed on one line.
    /// </summary>
    private static List<Piece> Pieces(string text)
    {
        var pieces = new List<Piece>();
        var lines = text.Split('\n');
        for (var line = 0; line < lines.Length; line++)
        {
            var leads = true;
            foreach (var (label, value) in SplitAtLabels(lines[line]))
            {
                // A label owns the first part only: "Ad Soyad: Ayşe Yılmaz, Merkez mah." goes on with the address.
                var parts = label is Field.Address ? [value] : PieceSeparator().Split(value);
                for (var i = 0; i < parts.Length; i++)
                {
                    var (owner, cleaned) = BareLabel(i == 0 ? label : null, Clean(parts[i]));
                    if (cleaned.Length == 0 && owner is null)
                        continue;
                    if (owner is null && IsSmallTalk(cleaned))
                        continue;
                    pieces.Add(new Piece(owner, cleaned, line, leads));
                    leads = false;
                }
            }
        }
        return pieces;
    }

    /// <summary>
    /// A label written without its colon — "Adres Konuk sever mah…" at the start of a piece, or a "CEP" left at its end
    /// once the number after it was taken — taken off, the piece given to its field.
    /// </summary>
    private static (Field? Label, string Text) BareLabel(Field? label, string text)
    {
        var words = WordPattern().Matches(text);
        if (label is null && words.Count > 1)
        {
            for (var take = Math.Min(MaxLabelWords, words.Count - 1); take > 0; take--)
            {
                var key = OrderSearchText.Compact(string.Concat(words.Take(take).Select(w => w.Value)));
                if (BareLabels.Contains(key) && Labels.TryGetValue(key, out var field))
                {
                    label = field;
                    text = Clean(text[(words[take - 1].Index + words[take - 1].Length)..]);
                    words = WordPattern().Matches(text);
                    break;
                }
            }
        }
        if (
            words.Count > 1
            && Labels.GetValueOrDefault(OrderSearchText.Compact(words[^1].Value)) == Field.Phone
            && BareLabels.Contains(OrderSearchText.Compact(words[^1].Value))
        )
            text = Clean(text[..words[^1].Index]);
        return (label, text);
    }

    /// <summary>A line cut at each label — "İsim: Ayşe Tel: 0532… Adres: …" is three pieces, each with its label.</summary>
    private static IEnumerable<(Field? Label, string Value)> SplitAtLabels(string line)
    {
        var marks = new List<(int Start, int End, Field Field)>();
        foreach (Match colon in LabelEnd().Matches(line))
        {
            // The words just before the colon, longest first: "Alıcı Adı Soyadı", then "Adı Soyadı", then "Soyadı".
            var before = WordPattern().Matches(line[..colon.Index]).TakeLast(MaxLabelWords).ToList();
            for (var take = before.Count; take > 0; take--)
            {
                var words = before[^take..];
                if (marks.Count > 0 && words[0].Index < marks[^1].End)
                    continue;
                var key = OrderSearchText.Compact(string.Concat(words.Select(w => w.Value)));
                // Only words that stand right before the colon, with nothing but spaces and slashes between them.
                if (Labels.TryGetValue(key, out var field) && LabelSpan().IsMatch(line[words[0].Index..colon.Index]))
                {
                    marks.Add((words[0].Index, colon.Index + colon.Length, field));
                    break;
                }
            }
        }

        if (marks.Count == 0)
        {
            yield return (null, line);
            yield break;
        }
        if (marks[0].Start > 0)
            yield return (null, line[..marks[0].Start]);
        for (var i = 0; i < marks.Count; i++)
        {
            var end = i + 1 < marks.Count ? marks[i + 1].Start : line.Length;
            yield return (marks[i].Field, line[marks[i].End..end]);
        }
    }

    /// <summary>
    /// The province and the district, read from the pieces left once the name is taken — with the spots they were read
    /// from, so the address can leave them out.
    /// </summary>
    /// <remarks>
    /// Where a place name stands matters as much as what it is. People write the province and the district at the start
    /// or the end of a line, side by side; in the middle of a line the same word is part of something else — "Aydın Kent
    /// Sitesi", "çay bahçesi", "bodrum kat". So a pair the list confirms wins, nearest together first; a province alone
    /// counts only at the edge of a line, and so does a district alone.
    /// </remarks>
    private static (
        string? City,
        string? District,
        IReadOnlyList<string> CityCandidates,
        IReadOnlyList<string> DistrictCandidates,
        List<(int Piece, int Start, int Length)> Used
    ) Places(List<Piece> pieces)
    {
        var words = new List<Word>();
        for (var p = 0; p < pieces.Count; p++)
        {
            var inPiece = 0;
            foreach (Match m in WordPattern().Matches(pieces[p].Text))
                words.Add(new Word(p, inPiece++, m.Index, m.Index + m.Length, OrderSearchText.Compact(m.Value)));
        }

        // The last word of each piece that is not a bare number — a postal code may follow the place.
        var lastWord = words
            .GroupBy(w => w.Piece)
            .ToDictionary(g => g.Key, g => g.LastOrDefault(w => !w.Key.All(char.IsDigit), g.Last()).InPiece);

        var cityHits = new List<Hit>();
        var districtHits = new List<Hit>();
        for (var i = 0; i < words.Count; i++)
        {
            // A place name followed by a street word is that street's name, and so is every shorter run inside it:
            // "Eyüp Sultan Mh." names a neighbourhood, so "Eyüp" alone is not the district.
            var streetName = 0;
            var key = new StringBuilder();
            for (var n = 1; n <= MaxPlaceWords && i + n <= words.Count && words[i + n - 1].Piece == words[i].Piece; n++)
            {
                if (MakesItAStreet.Contains(words[i + n - 1].Key))
                    break;
                key.Append(words[i + n - 1].Key);
                var after = i + n < words.Count && words[i + n].Piece == words[i].Piece ? words[i + n].Key : null;
                var isPlace =
                    TurkeyPlaces.FindCity(key.ToString()) is not null
                    || TurkeyPlaces.CitiesWithDistrict(key.ToString()).Count > 0;
                if (isPlace && after is not null && MakesItAStreet.Contains(after))
                    streetName = n;
            }

            key.Clear();
            for (var n = 1; n <= MaxPlaceWords && i + n <= words.Count && words[i + n - 1].Piece == words[i].Piece; n++)
            {
                var word = words[i + n - 1];
                if (MakesItAStreet.Contains(word.Key))
                    break;
                key.Append(word.Key);
                if (n <= streetName)
                    continue;
                var labelled = pieces[word.Piece].Label is Field.City or Field.District or Field.Place;
                var edge = labelled || words[i].InPiece == 0 || word.InPiece >= lastWord[word.Piece];
                var hit = new Hit(i, n, key.ToString(), edge);
                if (TurkeyPlaces.FindCity(hit.Key) is not null)
                    cityHits.Add(hit);
                if (TurkeyPlaces.CitiesWithDistrict(hit.Key).Count > 0)
                    districtHits.Add(hit);
            }
        }

        // A labelled piece outranks a place met in passing: "İl: Bursa" is the province even if "Ankara Cd." is the street.
        cityHits = Labelled(cityHits, words, pieces, Field.City) ?? cityHits;
        districtHits = Labelled(districtHits, words, pieces, Field.District) ?? districtHits;

        string? city = null;
        string? district = null;
        IReadOnlyList<string> candidates = [];
        IReadOnlyList<string> districtCandidates = [];
        var used = new List<Hit>();

        // Every pair the list confirms, side by side or both at the edges of their lines: the nearest, then the latest.
        var pair = (
            from c in cityHits
            from d in districtHits
            where !Overlaps(c, d) && TurkeyPlaces.FindDistrict(c.Key, d.Key) is not null
            let gap = Gap(c, d)
            where gap <= 2 || c.Edge && d.Edge
            orderby gap, Math.Max(c.First, d.First) descending
            select (City: c, District: d)
        ).FirstOrDefault();

        if (pair != default)
        {
            city = TurkeyPlaces.FindCity(pair.City.Key)!;
            used.Add(pair.City);

            // Every district of that province the message names where a place is named — at an edge, or beside the
            // province. Two of them ("Adana Seyhan … Çukurova Adana") is the customer's own contradiction: asked, not
            // guessed, and both stay in the address for the person to read.
            var named = districtHits
                .Where(d =>
                    d.Edge
                    || cityHits.Any(c => !Overlaps(c, d) && Gap(c, d) <= 2 && TurkeyPlaces.FindCity(c.Key) == city)
                )
                .Select(d => TurkeyPlaces.FindDistrict(city, d.Key))
                .OfType<string>()
                .Append(TurkeyPlaces.FindDistrict(city, pair.District.Key)!)
                .Distinct()
                .ToList();
            if (named.Count == 1)
            {
                district = named[0];
                used.Add(pair.District);
            }
            else
                districtCandidates = named;
        }
        else if (cityHits.LastOrDefault(h => h.Edge) is { Key: not null } cityAlone)
        {
            city = TurkeyPlaces.FindCity(cityAlone.Key);
            used.Add(cityAlone);
        }
        else if (districtHits.Where(h => h.Edge).Select(h => h.Key).Distinct().Count() > 1)
        {
            // Two different districts and no province: nothing to go on — the person entering the order picks both.
        }
        else if (districtHits.LastOrDefault(h => h.Edge) is { Key: not null } districtAlone)
        {
            // A district only one province has names the province too; one several share leaves the province to pick.
            candidates = TurkeyPlaces.CitiesWithDistrict(districtAlone.Key);
            city = candidates.Count == 1 ? candidates[0] : null;
            district = TurkeyPlaces.FindDistrict(city ?? candidates[0], districtAlone.Key);
            candidates = city is null ? candidates : [];
            used.Add(districtAlone);
        }

        var spots = used.Select(h =>
                (words[h.First].Piece, words[h.First].Start, words[h.First + h.Count - 1].End - words[h.First].Start)
            )
            .ToList();
        return (city, district, candidates, districtCandidates, spots);
    }

    /// <summary>The hits inside pieces a label gave to this field — or null when no such piece holds one.</summary>
    private static List<Hit>? Labelled(List<Hit> hits, List<Word> words, List<Piece> pieces, Field field)
    {
        var labelled = hits.Where(h => pieces[words[h.First].Piece].Label is { } l && (l == field || l == Field.Place))
            .ToList();
        return labelled.Count > 0 ? labelled : null;
    }

    private static bool Overlaps(Hit a, Hit b) => a.First < b.First + b.Count && b.First < a.First + a.Count;

    /// <summary>The words between two runs.</summary>
    private static int Gap(Hit a, Hit b) => Math.Max(a.First, b.First) - Math.Min(a.First + a.Count, b.First + b.Count);

    /// <summary>A piece's text with the province and the district taken out.</summary>
    private static string Remove(string text, IEnumerable<(int Piece, int Start, int Length)> spots)
    {
        foreach (var spot in spots.OrderByDescending(s => s.Start))
            text = text.Remove(spot.Start, spot.Length);
        return text;
    }

    private static bool IsWholeLine(List<Piece> pieces, Piece piece) => pieces.Count(p => p.Line == piece.Line) == 1;

    private static List<string> Words(string text) =>
        [.. WordPattern().Matches(text).Select(m => OrderSearchText.Compact(m.Value))];

    /// <summary>Two to five words, no digit, nothing a street, a business or a greeting is made of, and no place.</summary>
    private static bool IsName(string text)
    {
        if (text.Any(char.IsDigit))
            return false;
        var words = Words(text);
        if (words.Count is < 2 or > 5)
            return false;
        if (words.Any(w => StreetWords.Contains(w) || NotAPerson.Contains(w) || Labels.ContainsKey(w)))
            return false;
        if (words.All(SmallTalk.Contains))
            return false;
        // Many names are districts too — Selçuk, Kartal, Kale — so a district word alone does not rule a person out. What
        // does: a place of several words ("Küçük Çekmece"), only places ("Kuşadası Aydın"), or a province anywhere but
        // last, where it is a surname as often as a province ("Bahar Karaman", "Yeşim Muğla"; "Aydın" is a first name too).
        if (HasPlaceOfSeveralWords(words))
            return false;
        if (words.All(w => TurkeyPlaces.FindCity(w) is not null || TurkeyPlaces.CitiesWithDistrict(w).Count > 0))
            return false;
        return !words.SkipLast(1).Any(w => w != "aydin" && TurkeyPlaces.FindCity(w) is not null);
    }

    private static bool HasPlaceOfSeveralWords(List<string> words)
    {
        for (var i = 0; i < words.Count; i++)
        {
            for (var n = 2; n <= MaxPlaceWords && i + n <= words.Count; n++)
            {
                var key = string.Concat(words.GetRange(i, n));
                if (TurkeyPlaces.FindCity(key) is not null || TurkeyPlaces.CitiesWithDistrict(key).Count > 0)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// A full name written twice in a row ("berfin ay Berfin Ay"), once. Two words alike ("Kartal Kartal") may be a
    /// person's own name and are left as written.
    /// </summary>
    private static string Once(string name)
    {
        var words = WordPattern().Matches(name);
        if (words.Count < 4 || words.Count % 2 != 0)
            return name;
        var half = words.Count / 2;
        var first = OrderSearchText.Compact(string.Concat(words.Take(half).Select(w => w.Value)));
        var second = OrderSearchText.Compact(string.Concat(words.Skip(half).Select(w => w.Value)));
        return first == second ? Clean(name[..words[half].Index]) : name;
    }

    /// <summary>
    /// What a name label is followed by, if it reads as a name: words alone, five at most, none a street's or a
    /// business's ("Ad Soyad: İzmirim Apt" is an address in the wrong box).
    /// </summary>
    private static bool IsLabelledName(string text)
    {
        var words = Words(text);
        return !text.Any(char.IsDigit)
            && words.Count is >= 1 and <= 5
            && !words.Any(w => StreetWords.Contains(w) || NotAPerson.Contains(w));
    }

    private static bool IsSmallTalk(string text)
    {
        var words = Words(text);
        return words.Count > 0 && words.All(SmallTalk.Contains);
    }

    /// <summary>One space between words, and no separators left hanging at either end.</summary>
    private static string Clean(string text) =>
        SpaceRun().Replace(text, " ").Trim(' ', '/', '-', ',', '.', ';', ':', '|');

    // A mobile number however it is spaced: +90 / 90 / 0 / nothing, then 5xx and seven digits — on one line.
    [GeneratedRegex(
        @"(?<!\d)(?:\+?[ ]*9[ ]*0[ \-.]*)?(?:0[ \-.]*)?\(?[ ]*0?[ ]*5\d{2}[ ]*\)?[ \-.]*\d{3}[ \-.]*\d{2}[ \-.]*\d{2}(?!\d)"
    )]
    private static partial Regex MobilePattern();

    // A landline, only with its trunk zero or the country code in front, so a run of address numbers is not one.
    [GeneratedRegex(@"(?<!\d)(?:\+?[ ]*90|0)[ \-.]*\(?[ ]*[2-4]\d{2}[ ]*\)?[ \-.]*\d{3}[ \-.]*\d{2}[ \-.]*\d{2}(?!\d)")]
    private static partial Regex LandlinePattern();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\s*[:=]")]
    private static partial Regex LabelEnd();

    [GeneratedRegex(@"^[\p{L}\s/]+$")]
    private static partial Regex LabelSpan();

    // A semicolon right before a digit is a mistyped colon ("Kat;7", "no;26"), not a separator.
    [GeneratedRegex(@"\s*[,|]\s*|\s*;(?!\s*\d)\s*|\s+[-–—]\s+")]
    private static partial Regex PieceSeparator();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex SpaceRun();

    // Every Unicode space but the plain one: no-break (U+00A0), narrow no-break (U+202F), figure (U+2007) …
    [GeneratedRegex(@"[\p{Zs}-[ ]]")]
    private static partial Regex SpaceSeparator();

    // Marks that draw nothing: left-to-right and right-to-left marks, embeddings and isolates, the byte order mark.
    [GeneratedRegex("[\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF]")]
    private static partial Regex InvisibleMark();
}
