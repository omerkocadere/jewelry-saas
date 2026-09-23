namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>
/// Products tablosunun 35 kolonu. Kaynak ve hedef semalari
/// birebir ayni oldugu icin tek kayit tipi ikisini de temsil eder.
/// </summary>
internal sealed record ProductRow
{
    public required int Id { get; init; }
    public required string Code { get; init; }
    public required int PricingMode { get; init; }
    public int? MetalType { get; init; }
    public int? Purity { get; init; }
    public decimal? GrossWeight { get; init; }
    public decimal? NetWeight { get; init; }
    public decimal? Workmanship { get; init; }
    public decimal? FixedCost { get; init; }
    public int? FixedCostCurrency { get; init; }
    public required decimal ProfitMargin { get; init; }
    public required int State { get; init; }
    public DateTimeOffset? TrashedAt { get; init; }
    public required bool IsPublic { get; init; }
    public string? ShortCode { get; init; }
    public string? CustomBarcode { get; init; }
    public string? Description { get; init; }
    public required int TenantId { get; init; }
    public required int StoreId { get; init; }
    public required int CategoryId { get; init; }
    public required DateTimeOffset Created { get; init; }
    public int? CreatedBy { get; init; }
    public DateTimeOffset? LastModified { get; init; }
    public int? LastModifiedBy { get; init; }
    public required bool IsDeleted { get; init; }
    public DateTimeOffset? DeletedAt { get; init; }
    public int? DeletedBy { get; init; }
    public DateTimeOffset? SoldAt { get; init; }
    public string? SoldByUserFullName { get; init; }
    public int? SoldByUserId { get; init; }
    public int? SoldCurrencyCode { get; init; }
    public decimal? SoldPrice { get; init; }
    public string? ProductName { get; init; }
    public decimal? MeasurementValue { get; init; }
    public decimal? SoldFineValue { get; init; }
}

internal sealed record StoreRow(int Id, string Name, string? Description);

internal sealed record UserRow(int Id, string FirstName, string LastName)
{
    public string FullName => $"{FirstName} {LastName}".Trim();
}

internal sealed record CategoryRow(int Id, string Code, string Name);

/// <summary>Kopyalama oncesi hedef tenant'in durumu — esleme ve degismezlik kontrolleri buradan beslenir.</summary>
internal sealed record TargetState
{
    public required string TenantName { get; init; }
    public required IReadOnlyList<StoreRow> Stores { get; init; }
    public required IReadOnlyList<UserRow> Users { get; init; }
    public required IReadOnlyDictionary<int, CategoryRow> CategoriesById { get; init; }

    /// <summary>Kategori basina bir sonraki urun kodunun baslayacagi sira numarasi.</summary>
    public required IReadOnlyDictionary<int, int> CodeSequenceByCategory { get; init; }

    /// <summary>ProductCodeCounters'da o an yazili olan degerler — geri alma icin.</summary>
    public required IReadOnlyDictionary<int, int> ExistingCountersByCategory { get; init; }

    public required int ProductCount { get; init; }

    /// <summary>Diger tenantlarin urun sayisi. Commit oncesi degismedigi dogrulanir.</summary>
    public required int OtherTenantProductCount { get; init; }
}

/// <summary>Kaynak satici / urun ekleyen kullanicilarin hedef kullanicilara eslenmesi.</summary>
internal sealed record UserMapping(UserRow Source, UserRow Target, int SaleCount, int CreatedCount);

/// <summary>Geri alma icin diske yazilan durum.</summary>
internal sealed record CloneState
{
    public required string CompletedAtUtc { get; init; }
    public required int TenantId { get; init; }
    public required int FirstProductId { get; init; }
    public required int LastProductId { get; init; }
    public required int ProductCount { get; init; }
    /// <summary>
    /// Yalnizca eski kosularda dolu: arac eskiden eksik magazayi kendisi aciyordu. Artik acmiyor
    /// (<see cref="CloneMapper.AssignStores"/>), ama o kosularin geri alinabilmesi icin okunuyor.
    /// </summary>
    public int? CreatedStoreId { get; init; }

    /// <summary>Kosu oncesi ProductCodeCounters degerleri. Anahtar yoksa satir da yoktu.</summary>
    public required Dictionary<int, int> PreviousCountersByCategory { get; init; }
}
