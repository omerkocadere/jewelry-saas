using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Turns what the source read into entries — refusing the whole list rather than keeping part of one.</summary>
/// <remarks>A row this code does not understand (a fifth sanction type, a row without a name) means MASAK changed its
/// format. Half a list screened as if whole is worse than yesterday's whole list, so the refresh keeps the old one.</remarks>
public static class FreezeListRecords
{
    public static IReadOnlyList<FreezeListEntry> ToEntries(IReadOnlyList<FreezeListRecord> records)
    {
        if (records.Count == 0)
            throw new FreezeListFormatException("MASAK returned an empty list.");

        var entries = new List<FreezeListEntry>(records.Count);
        foreach (var record in records)
        {
            var section =
                SectionOf(record.Sanction)
                ?? throw new FreezeListFormatException(
                    $"Row {record.SourceNumber} has a sanction type this code does not know."
                );
            var name =
                Clean(record.Name) ?? throw new FreezeListFormatException($"Row {record.SourceNumber} has no name.");

            entries.Add(
                new FreezeListEntry
                {
                    SourceNumber = record.SourceNumber,
                    Section = section,
                    FullName = name,
                    OtherNames = Clean(record.OtherNames),
                    IdentityText = Clean(record.IdentityText),
                    Nationality = Clean(record.Nationality),
                    OtherNationality = Clean(record.OtherNationality),
                    BirthDate = Clean(record.BirthDate),
                    BirthPlace = Clean(record.BirthPlace),
                    MotherName = Clean(record.MotherName),
                    FatherName = Clean(record.FatherName),
                    Organization = Clean(record.Organization),
                    Decision = Clean(record.Decision),
                }
            );
        }

        if (entries.DistinctBy(e => e.SourceNumber).Count() != entries.Count)
            throw new FreezeListFormatException("MASAK returned the same row number twice.");

        return entries;
    }

    /// <summary>The section a published sanction type names. Compared folded, so İ/I and case cannot break it.</summary>
    public static FreezeListSection? SectionOf(string? published)
    {
        if (string.IsNullOrWhiteSpace(published))
            return null;

        var folded = NameKeys.Fold(published);
        if (folded.Contains("BMGK", StringComparison.Ordinal))
            return FreezeListSection.UnSecurityCouncil;
        if (folded.Contains("YABANCI ULKE", StringComparison.Ordinal))
            return FreezeListSection.ForeignRequest;
        if (folded.Contains("IC DONDURMA", StringComparison.Ordinal))
            return FreezeListSection.Domestic;
        if (folded.Contains("7262", StringComparison.Ordinal))
            return FreezeListSection.WeaponsOfMassDestruction;
        return null;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
