using Sqids;

namespace KuyumSmart.Tools.CloneToTenant1;

/// <summary>
/// Kaynak satirlari hedef tenant'a uygun hale getirir. Saf hesaplama — hicbir veritabani
/// erisimi yok, boylece --dry-run ile --commit birebir ayni sonucu uretir.
/// </summary>
internal sealed class CloneMapper(int targetTenantId)
{
    // ShortCodeService ile ayni alfabe ve MinLength (appsettings.json -> ShortCode:MinLength = 5).
    // Farkli olursa uretilen kod, servisin decode sirasindaki round-trip dogrulamasindan
    // gecemez ve paylasim/QR linki sessizce kirilir.
    private const string ShortCodeAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int ShortCodeMinLength = 5;

    // ProductCodeRules.MaxLength = 9; uretilen bicim {3 harf}-{5 hane} tam olarak dokuz karakter.
    private const int MaxCodeSequence = 99_999;
    private const int MaxCodeLength = 9;

    private readonly SqidsEncoder<int> _sqids = new(
        new SqidsOptions { Alphabet = ShortCodeAlphabet, MinLength = ShortCodeMinLength }
    );

    /// <summary>
    /// Magazalari sirayla eslestirir; kaynakta hedeften fazla magaza varsa fazlasi kaynak
    /// adiyla acilir. Uc magazayi ikiye sikistirmak yerine ucuncusunu acmak, magaza filtresini
    /// ve magaza kirilimi raporlarini anlamli tutuyor.
    /// </summary>
    public static IReadOnlyList<StoreAssignment> AssignStores(
        IReadOnlyList<StoreRow> sourceStores,
        IReadOnlyList<StoreRow> targetStores,
        IReadOnlyList<ProductRow> sourceProducts
    )
    {
        var productsByStore = sourceProducts.GroupBy(p => p.StoreId).ToDictionary(g => g.Key, g => g.Count());

        return
        [
            .. sourceStores.Select((source, index) =>
            {
                var target = index < targetStores.Count ? targetStores[index] : null;
                return new StoreAssignment(
                    source,
                    target?.Id,
                    target?.Name ?? source.Name,
                    productsByStore.GetValueOrDefault(source.Id)
                );
            }),
        ];
    }

    /// <summary>
    /// Kaynak kullanicilari hedef kullanicilara eslestirir. Siralama satis sayisina gore: en cok
    /// satan kaynak satici, hedefin en dusuk Id'li — yani en eski, gercek — hesabina duser.
    /// Duz Id sirasiyla eslestirmek en cok satan kisiyi bir cihaz hesabina baglayabiliyordu.
    /// </summary>
    public static IReadOnlyList<UserMapping> AssignUsers(
        IReadOnlyList<UserRow> sourceUsers,
        IReadOnlyList<UserRow> targetUsers,
        IReadOnlyList<ProductRow> sourceProducts
    )
    {
        if (targetUsers.Count == 0)
            throw new InvalidOperationException("DURDURULDU: hedef tenant'in hic kullanicisi yok.");

        var salesByUser = sourceProducts
            .Where(p => p.SoldByUserId.HasValue)
            .GroupBy(p => p.SoldByUserId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var createdByUser = sourceProducts
            .Where(p => p.CreatedBy.HasValue)
            .GroupBy(p => p.CreatedBy!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var ranked = sourceUsers
            .OrderByDescending(u => salesByUser.GetValueOrDefault(u.Id))
            .ThenByDescending(u => createdByUser.GetValueOrDefault(u.Id))
            .ThenBy(u => u.Id)
            .ToList();

        return
        [
            .. ranked.Select((source, index) => new UserMapping(
                source,
                // Hedefte daha az kullanici varsa basa donuyoruz ki esleme eksik kalmasin.
                targetUsers[index % targetUsers.Count],
                salesByUser.GetValueOrDefault(source.Id),
                createdByUser.GetValueOrDefault(source.Id)
            )),
        ];
    }

    /// <summary>
    /// Kaynak satirlari hedef tenant'a donusturur. Id'ler <paramref name="firstProductId"/>'den
    /// itibaren ardisik; ShortCode bu Id uzerinden uretildigi icin Id'lerin onceden bilinmesi sart.
    /// </summary>
    public TransformResult Transform(
        IReadOnlyList<ProductRow> sourceProducts,
        IReadOnlyDictionary<int, int> storeMap,
        IReadOnlyDictionary<int, UserRow> userMap,
        IReadOnlyDictionary<int, CategoryRow> categories,
        IReadOnlyDictionary<int, int> codeSequenceStart,
        int firstProductId
    )
    {
        var sequences = new Dictionary<int, int>(codeSequenceStart);
        var firstCode = new Dictionary<int, string>();
        var lastCode = new Dictionary<int, string>();
        var countByCategory = new Dictionary<int, int>();
        var rows = new List<ProductRow>(sourceProducts.Count);

        for (var index = 0; index < sourceProducts.Count; index++)
        {
            var source = sourceProducts[index];
            var newId = firstProductId + index;

            if (!categories.TryGetValue(source.CategoryId, out var category))
            {
                throw new InvalidOperationException(
                    $"DURDURULDU: kaynak urun {source.Id} kategori {source.CategoryId}'e bagli, hedefte boyle bir kategori yok."
                );
            }

            if (!storeMap.TryGetValue(source.StoreId, out var targetStoreId))
                throw new InvalidOperationException($"DURDURULDU: kaynak magaza {source.StoreId} eslenmedi.");

            var sequence = sequences.GetValueOrDefault(category.Id) + 1;
            sequences[category.Id] = sequence;

            if (sequence > MaxCodeSequence)
            {
                throw new InvalidOperationException(
                    $"DURDURULDU: {category.Code} kategorisinde sira {MaxCodeSequence} sinirini asti."
                );
            }

            var code = $"{category.Code}-{sequence:D5}";
            if (code.Length > MaxCodeLength)
                throw new InvalidOperationException($"DURDURULDU: uretilen kod '{code}' {MaxCodeLength} karakteri asiyor.");

            firstCode.TryAdd(category.Id, code);
            lastCode[category.Id] = code;
            countByCategory[category.Id] = countByCategory.GetValueOrDefault(category.Id) + 1;

            var seller = source.SoldByUserId is { } sellerId ? userMap.GetValueOrDefault(sellerId) : null;

            rows.Add(
                source with
                {
                    Id = newId,
                    TenantId = targetTenantId,
                    Code = code,
                    ShortCode = _sqids.Encode(targetTenantId, newId),
                    StoreId = targetStoreId,
                    // Kaynakta hepsi zaten null; yine de tasimiyoruz ki hedefteki dolu
                    // barkodlarla UNIQUE(TenantId, CustomBarcode) filtreli indeksinde carpismasin.
                    CustomBarcode = null,
                    SoldByUserId = seller?.Id,
                    SoldByUserFullName = seller?.FullName,
                    CreatedBy = MapUser(source.CreatedBy, userMap),
                    LastModifiedBy = MapUser(source.LastModifiedBy, userMap),
                    DeletedBy = MapUser(source.DeletedBy, userMap),
                }
            );
        }

        var ranges = countByCategory
            .OrderBy(pair => pair.Key)
            .Select(pair => new CodeRange(
                categories[pair.Key].Code,
                firstCode[pair.Key],
                lastCode[pair.Key],
                pair.Value
            ))
            .ToList();

        return new TransformResult(rows, ranges, sequences);
    }

    private static int? MapUser(int? sourceUserId, IReadOnlyDictionary<int, UserRow> userMap) =>
        sourceUserId is { } id && userMap.TryGetValue(id, out var target) ? target.Id : null;
}

internal sealed record TransformResult(
    IReadOnlyList<ProductRow> Rows,
    IReadOnlyList<CodeRange> CodeRanges,
    IReadOnlyDictionary<int, int> NewCounters
);
