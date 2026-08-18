namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>Kaynak magazanin hedefteki karsiligi. <see cref="TargetStoreId"/> null ise magaza acilacak.</summary>
internal sealed record StoreAssignment(StoreRow Source, int? TargetStoreId, string TargetStoreName, int ProductCount);

/// <summary>Bir kategori icin uretilecek kod araligi.</summary>
internal sealed record CodeRange(string CategoryCode, string First, string Last, int Count);

/// <summary>
/// Yazmadan once tamamen bellekte kurulan kopyalama plani. --dry-run bunu basar,
/// --commit ayni plani uygular; ikisi arasinda hesaplama farki yoktur.
/// </summary>
internal sealed record ClonePlan
{
    public required IReadOnlyList<ProductRow> SourceProducts { get; init; }
    public required IReadOnlyList<StoreAssignment> StoreAssignments { get; init; }
    public required IReadOnlyList<UserMapping> UserMappings { get; init; }
    public required IReadOnlyList<CodeRange> CodeRanges { get; init; }

    /// <summary>Kosu sonunda ProductCodeCounters'a yazilacak degerler.</summary>
    public required IReadOnlyDictionary<int, int> NewCountersByCategory { get; init; }

    /// <summary>Hedefte acilacak magazalar — kaynakta hedeften fazla magaza oldugunda dolar.</summary>
    public IReadOnlyList<StoreAssignment> StoresToCreate =>
        [.. StoreAssignments.Where(a => a.TargetStoreId is null)];

    public int ProductCount => SourceProducts.Count;
}
