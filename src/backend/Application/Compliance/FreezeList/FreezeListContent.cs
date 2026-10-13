using System.Security.Cryptography;
using System.Text;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Hashes of the list: the whole list's (did MASAK change it?) and one entry's (did this row change?).</summary>
public static class FreezeListContent
{
    /// <summary>The whole list's: row numbers included, so a list that only moved its names is still a changed list.</summary>
    public static string Hash(IEnumerable<FreezeListEntry> entries)
    {
        // Row by row: the whole list as one string is megabytes, and this runs each time MASAK is asked.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var entry in entries.OrderBy(e => e.SourceNumber))
            hash.AppendData(Encoding.UTF8.GetBytes($"{entry.SourceNumber}\u001F{Line(entry)}\u001E"));
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// One entry's, from what it says and never from where it sits. MASAK's row number is a position in an alphabetical
    /// list — one name added shifts everybody after it — so a fingerprint that carried it would call every entry a new one
    /// whenever the list changed, and the owner's "somebody else" would be forgotten about once a month.
    /// </summary>
    public static string Fingerprint(FreezeListEntry entry) => Sha256Hex(Line(entry));

    public static string Sha256Hex(string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Line(FreezeListEntry e) =>
        string.Join(
            '\u001F',
            (int)e.Section,
            e.FullName,
            e.OtherNames,
            e.IdentityText,
            e.Nationality,
            e.OtherNationality,
            e.BirthDate,
            e.BirthPlace,
            e.MotherName,
            e.FatherName,
            e.Organization,
            e.Decision
        );
}
